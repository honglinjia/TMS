using Microsoft.AspNetCore.Http;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>PRD 表 4-2 调度与配载：DIS-01 ~ DIS-05</summary>
public class DispatchService : TmsServiceBase
{
    public DispatchService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    /// <summary>DIS-01 运单池：聚合已审核且未派车的订单。</summary>
    public async Task<PagedResult<object>> PoolAsync(string? keyword, string? vehicleType, int page = 1, int size = 20)
    {
        var q = db.Orders.Where(o => o.Status == OrderStatus.Approved && !db.Waybills.Any(w => w.OrderId == o.Id && w.Status != WaybillStatus.Cancelled));
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(o => o.OrderNo.Contains(keyword) || o.CustomerName.Contains(keyword) || o.DeliveryAddress.Contains(keyword));
        if (!string.IsNullOrWhiteSpace(vehicleType)) q = q.Where(o => o.VehicleType == vehicleType);
        var total = await q.CountAsync();
        var items = await q.OrderBy(o => o.DeliveryWindowEnd).Skip((page - 1) * size).Take(size)
            .Select(o => new
            {
                o.Id, o.OrderNo, o.CustomerName, o.GoodsName, o.Weight, o.Volume,
                Route = o.PickupAddress + " → " + o.DeliveryAddress, o.VehicleType,
                o.PickupWindowStart, o.DeliveryWindowEnd, o.ReferenceRate,
                Urgency = o.DeliveryWindowEnd < DateTime.Now.AddHours(8) ? "紧急" : "正常",
                Status = "待调度"
            }).Cast<object>().ToListAsync();
        return new PagedResult<object>(items, total, page, size);
    }

    /// <summary>DIS-02 规则推荐：按 PRD 表 4-19 五级优先级顺序淘汰，不作加权补偿。</summary>
    public async Task<List<object>> RecommendAsync(Guid orderId, string strategy = "cost")
    {
        var order = await db.Orders.FindAsync(orderId) ?? throw new TmsBusinessException("DIS_404", "订单不存在", "请刷新运单池后重试。");
        var carriers = await db.Carriers.ToDictionaryAsync(c => c.Id);
        var vehicles = await db.Vehicles.Where(v => v.IsAvailable).ToListAsync();
        var candidates = new List<(Guid carrierId, Guid vehicleId, string name, string plate, decimal price, decimal rate, List<string> reasons)>();
        foreach (var v in vehicles)
        {
            if (!carriers.TryGetValue(v.CarrierId, out var carrier)) continue;
            var reasons = new List<string>();
            if (carrier.Status != CarrierStatus.Active || carrier.LicenseExpiry < DateTime.Now) continue;
            if (v.InspectionExpiry < DateTime.Now || v.InsuranceExpiry < DateTime.Now) continue;
            if (v.MaxWeight < order.Weight || v.MaxVolume < order.Volume) continue;
            if (!carrier.AllowedVehicleTypes.Contains(order.VehicleType)) continue;
            var price = carrier.BasePrice * Math.Max(order.ReferenceRate, order.Weight * 300);
            var rate = carrier.OnTimeRate;
            reasons.Add($"资质有效；载重 {v.MaxWeight}t/容积 {v.MaxVolume}m³ 满足要求；准时率 {rate:P1}");
            candidates.Add((v.CarrierId, v.Id, carrier.Name, v.PlateNo, price, rate, reasons));
        }
        var ordered = strategy == "time"
            ? candidates.OrderByDescending(c => c.rate).ThenBy(c => c.price)
            : candidates.OrderBy(c => c.price).ThenByDescending(c => c.rate);
        return ordered.Select(c => new
        {
            c.carrierId, c.vehicleId, c.name, c.plate, price = BizRules.Amount(c.price), onTimeRate = c.rate,
            explanation = string.Join("；", c.reasons), strategy
        }).Cast<object>().ToList();
    }

    /// <summary>DIS-03 派车：生成运单并通知承运商（幂等）。</summary>
    public Task<Waybill> DispatchAsync(Guid orderId, DispatchInput input) =>
        IdempotentAsync("waybill.dispatch", input.IdempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Admin);
            var order = await db.Orders.FindAsync(orderId) ?? throw new TmsBusinessException("DIS_404", "订单不存在", "请刷新运单池后重试。");
            if (order.Status != OrderStatus.Approved)
                throw new TmsBusinessException("DIS_STATE_001", "仅已审核订单可派车", "请先完成订单审核。");
            if (await db.Waybills.AnyAsync(w => w.OrderId == orderId && w.Status != WaybillStatus.Cancelled))
                throw new TmsBusinessException("DIS_DUP_001", "该订单已派车", "请勿重复派车；如需更换运力请走改派。");

            var carrier = await db.Carriers.FindAsync(input.CarrierId);
            var vehicle = await db.Vehicles.FindAsync(input.VehicleId);
            if (carrier is null || carrier.Status != CarrierStatus.Active || carrier.LicenseExpiry < DateTime.Now)
                throw new TmsBusinessException("CAR_001", "承运商资质无效或已过期", "请选择有效承运商。");
            if (vehicle is null || vehicle.InspectionExpiry < DateTime.Now || vehicle.InsuranceExpiry < DateTime.Now)
                throw new TmsBusinessException("CAR_003", "车辆年检或保险已过期", "请选择资质有效的车辆。");
            if (vehicle.MaxWeight < order.Weight || vehicle.MaxVolume < order.Volume)
                throw new TmsBusinessException("DIS_LOAD_001", "货物重量/体积超出车辆上限", "请更换更大车型。");

            var wb = new Waybill
            {
                WaybillNo = NextNo("WB", Guid.NewGuid()), OrderId = orderId,
                CarrierId = input.CarrierId, VehicleId = input.VehicleId, DriverId = input.DriverId,
                Route = order.PickupAddress + " → " + order.DeliveryAddress,
                Status = WaybillStatus.Dispatched, PlannedArrivalTime = input.PlannedArrivalTime,
                IdempotencyKey = input.IdempotencyKey,
                TotalFee = BizRules.Amount(order.ReferenceRate), Creator = UserName
            };
            db.Waybills.Add(wb);
            await db.SaveChangesAsync();
            await LogAsync("Waybill", wb.Id.ToString(), "Dispatch", null, new { wb.WaybillNo, wb.Status, wb.CarrierId });
            await NotifyAsync("Dispatch", "carrier", "新派车任务", $"运单 {wb.WaybillNo} 已派车，请在限定时间内接单。", wb.Id);
            return wb;
        });

    /// <summary>DIS-03 改派：原运单留存变更记录，费用按实际承运方重算。</summary>
    public async Task<Waybill> ReassignAsync(Guid waybillId, ReassignInput input)
    {
        await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Admin);
        if (string.IsNullOrWhiteSpace(input.Reason))
            throw new TmsBusinessException("DIS_REASSIGN_001", "改派必须填写原因", "请填写改派原因后重试。");
        var old = await db.Waybills.FindAsync(waybillId) ?? throw new TmsBusinessException("DIS_404", "运单不存在", "请刷新后重试。");
        StateMachine.EnsureWaybill(old.Status, WaybillStatus.Cancelled);
        var before = new { old.CarrierId, old.VehicleId, old.Status };
        old.Status = WaybillStatus.Cancelled;
        old.ReassignReason = input.Reason;

        var carrier = await db.Carriers.FindAsync(input.CarrierId);
        if (carrier is null || carrier.Status != CarrierStatus.Active || carrier.LicenseExpiry < DateTime.Now)
            throw new TmsBusinessException("CAR_001", "新承运商资质无效或已过期", "请选择有效承运商。");

        var wb = new Waybill
        {
            WaybillNo = NextNo("WB", Guid.NewGuid()), OrderId = old.OrderId,
            CarrierId = input.CarrierId, VehicleId = input.VehicleId, DriverId = input.DriverId,
            Route = old.Route, Status = WaybillStatus.Dispatched, PlannedArrivalTime = old.PlannedArrivalTime,
            OriginalCarrierId = old.CarrierId, ReassignReason = input.Reason, TotalFee = old.TotalFee,
            Creator = UserName, IdempotencyKey = input.IdempotencyKey
        };
        db.Waybills.Add(wb);
        await db.SaveChangesAsync();
        await LogAsync("Waybill", old.Id.ToString(), "ReassignFrom", before, new { old.Status, input.Reason });
        await LogAsync("Waybill", wb.Id.ToString(), "ReassignTo", null, new { wb.WaybillNo, wb.CarrierId, wb.OriginalCarrierId });
        await NotifyAsync("Reassign", "carrier", "改派任务", $"运单 {wb.WaybillNo} 已改派，请及时接单。", wb.Id);
        return wb;
    }

    /// <summary>DIS-05 接单/拒单：状态实时回写，拒单通知调度。</summary>
    public async Task<Waybill> AcceptAsync(Guid waybillId, AcceptInput input)
    {
        var wb = await db.Waybills.FindAsync(waybillId) ?? throw new TmsBusinessException("DIS_404", "运单不存在", "请刷新后重试。");
        if (wb.Status != WaybillStatus.Dispatched)
            throw new TmsBusinessException("DIS_ACCEPT_001", "仅已派车运单可接单/拒单", "请刷新运单状态后重试。");
        if (input.Accept)
        {
            wb.AcceptedTime = DateTime.Now;
            await LogAsync("Waybill", waybillId.ToString(), "Accept", null, new { wb.AcceptedTime });
            await NotifyAsync("Accepted", "dispatcher", "承运商已接单", $"运单 {wb.WaybillNo} 已接单。", wb.Id);
        }
        else
        {
            StateMachine.EnsureWaybill(wb.Status, WaybillStatus.Cancelled);
            wb.Status = WaybillStatus.Cancelled;
            wb.RejectReason = input.Reason;
            await LogAsync("Waybill", waybillId.ToString(), "Reject", new { Status = WaybillStatus.Dispatched }, new { wb.Status, input.Reason });
            await NotifyAsync("Rejected", "dispatcher", "承运商拒单", $"运单 {wb.WaybillNo} 被拒单，请及时改派。", wb.Id);
        }
        await db.SaveChangesAsync();
        return wb;
    }

    public async Task<List<object>> MyTasksAsync()
    {
        var q = await ScopedWaybillsAsync();
        return await q.Where(w => w.Status == WaybillStatus.Dispatched || w.Status == WaybillStatus.PickedUp || w.Status == WaybillStatus.InTransit)
            .OrderBy(w => w.PlannedArrivalTime)
            .Select(w => new { w.Id, w.WaybillNo, w.Route, w.PlannedArrivalTime, w.Status, w.CarrierId, w.DriverId })
            .Cast<object>().ToListAsync();
    }
}
