using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>
/// P2 M2（PRD V2.0 增补）：POR-01~04 货主自助下单 / 在线查单 / 轨迹查询 / 对账查询。
/// 数据范围沿用 PRD 通用规则：customer 仅本人订单与关联运单，跨范围返回空集或 AUTH_403。
/// </summary>
public class PortalService : TmsServiceBase
{
    private readonly OrderService orders;
    private readonly TrackService track;
    private readonly PhaseOneEnhanceService enhance;

    public PortalService(TmsDbContext db, IHttpContextAccessor http, OrderService orders,
        TrackService track, PhaseOneEnhanceService enhance) : base(db, http)
    {
        this.orders = orders; this.track = track; this.enhance = enhance;
    }

    private async Task EnsureCustomerAsync()
    {
        await EnsurePermissionAsync(UserRole.Customer, UserRole.Admin);
    }

    /// <summary>POR-01 自助下单：复用建单服务与幂等，状态自动进入 PendingReview。</summary>
    public Task<TransportOrder> CreateOrderAsync(CreateOrderInput input) =>
        IdempotentAsync("portal.order", input.IdempotencyKey, async () =>
        {
            await EnsureCustomerAsync();
            var created = await orders.CreateAsync(input);
            // POR-01：门户下单即提交审核，状态应为 PendingReview（区别于内部 API 的草稿入口）
            var submitKey = string.IsNullOrWhiteSpace(input.IdempotencyKey) ? null : input.IdempotencyKey + ":submit";
            var submitted = await orders.SubmitAsync(created.Id, submitKey);
            await LogAsync("PortalOrder", submitted.Id.ToString(), "Create", null, new { submitted.OrderNo, submitted.Status });
            return submitted;
        });

    /// <summary>POR-02 订单查询：仅本人订单。</summary>
    public async Task<List<PortalOrderDto>> OrdersAsync(string? keyword, OrderStatus? status)
    {
        var q = await ScopedOrdersAsync();
        if (status.HasValue) q = q.Where(o => o.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
            q = q.Where(o => o.OrderNo.Contains(keyword) || o.GoodsName.Contains(keyword) || o.DeliveryAddress.Contains(keyword));
        return await q.OrderByDescending(o => o.CreationTime).Select(o => new PortalOrderDto(
            o.Id, o.OrderNo, o.CustomerName, o.GoodsName,
            o.PickupAddress + " → " + o.DeliveryAddress, o.Status, o.CreationTime,
            db.Waybills.Where(w => w.OrderId == o.Id && w.Status != WaybillStatus.Cancelled)
                .Select(w => (Guid?)w.Id).FirstOrDefault())).ToListAsync();
    }

    /// <summary>POR-02 订单详情（含关联运单摘要）。</summary>
    public async Task<object?> OrderDetailAsync(Guid id)
    {
        var scope = await ScopedOrdersAsync();
        var order = await scope.FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return null;
        var wbs = await db.Waybills.Where(w => w.OrderId == id)
            .Select(w => new { w.Id, w.WaybillNo, w.Status, w.Route, w.PlannedArrivalTime, w.CarrierId })
            .ToListAsync();
        return new { order, waybills = wbs };
    }

    /// <summary>POR-03 节点轨迹；非本人运单返回 AUTH_403。</summary>
    public async Task<PortalTrackDto> TrackAsync(Guid waybillId)
    {
        var scope = await ScopedWaybillsAsync();
        var wb = await scope.FirstOrDefaultAsync(w => w.Id == waybillId)
            ?? throw new TmsBusinessException("AUTH_403", "无权查看该运单轨迹", "请切换到有权限的账号。");
        var replay = await track.ReplayAsync(wb.Id);
        return new PortalTrackDto(wb.Id, wb.WaybillNo, replay.Points, replay.PointCount);
    }

    /// <summary>POR-03 定位点（复用 TRK-01 数据）。</summary>
    public async Task<List<TrackPointDtoEx>> PointsAsync(Guid waybillId)
    {
        var scope = await ScopedWaybillsAsync();
        if (!await scope.AnyAsync(w => w.Id == waybillId))
            throw new TmsBusinessException("AUTH_403", "无权查看该运单轨迹", "请切换到有权限的账号。");
        return await enhance.PointsAsync(waybillId);
    }

    /// <summary>POR-04 费用与对账摘要：金额含税 9%、2 位小数。</summary>
    public async Task<PortalFeeDto> FeesAsync(Guid waybillId)
    {
        var scope = await ScopedWaybillsAsync();
        var wb = await scope.FirstOrDefaultAsync(w => w.Id == waybillId)
            ?? throw new TmsBusinessException("AUTH_403", "无权查看该运单费用", "请切换到有权限的账号。");
        var amount = await db.FeeDetails.Where(f => f.WaybillId == waybillId).SumAsync(f => f.Amount);
        var statement = await db.Statements
            .Where(s => s.CarrierId == wb.CarrierId && s.PeriodStart <= wb.CreationTime && s.PeriodEnd >= wb.CreationTime)
            .OrderByDescending(s => s.CreationTime)
            .FirstOrDefaultAsync();
        return new PortalFeeDto(wb.Id, wb.WaybillNo, Math.Round(amount, 2),
            statement?.StatementNo, statement?.Status.ToString(),
            statement is null ? "" : $"{statement.PeriodStart:yyyy-MM-dd} ~ {statement.PeriodEnd:yyyy-MM-dd}");
    }
}
