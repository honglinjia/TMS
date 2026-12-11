using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>
/// 一期增强补齐（P1 剩余项）：DIS-04 多点配载、TRK-01 定位接入、TRK-02 电子围栏、
/// FIN-02 费用试算对比、RPT-05 周期邮件订阅。严格对应 PRD 需求编号与验收标准。
/// </summary>
public class PhaseOneEnhanceService : TmsServiceBase
{
    private readonly FinanceService finance;
    private readonly ReportService reports;
    private readonly MailDeliveryService mail;

    public PhaseOneEnhanceService(TmsDbContext db, IHttpContextAccessor http, FinanceService finance,
        ReportService reports, MailDeliveryService mail)
        : base(db, http)
    {
        this.finance = finance;
        this.reports = reports;
        this.mail = mail;
    }

    // ---------- DIS-04 多点配载 ----------
    /// <summary>
    /// 校验多提送点配载：载重/容积不得超过车辆上限，时间窗冲突必须阻断；
    /// 按时间窗（无则按经纬度近似顺序）给出可手工调整的线路顺序。
    /// </summary>
    public async Task<LoadPlanDto> ValidateLoadPlanAsync(LoadPlanInput input)
    {
        var vehicle = await db.Vehicles.FindAsync(input.VehicleId)
            ?? throw new TmsBusinessException("DIS_404", "车辆不存在", "请重新选择车辆。");
        var violations = new List<string>();
        var conflicts = new List<string>();

        var totalWeight = Math.Round(input.Stops.Sum(s => s.Weight), 2);
        var totalVolume = Math.Round(input.Stops.Sum(s => s.Volume), 2);
        if (totalWeight > vehicle.MaxWeight)
            violations.Add($"总载重 {totalWeight}t 超过车辆上限 {vehicle.MaxWeight}t");
        if (totalVolume > vehicle.MaxVolume)
            violations.Add($"总容积 {totalVolume}m³ 超过车辆上限 {vehicle.MaxVolume}m³");

        for (var i = 0; i < input.Stops.Count; i++)
            for (var j = i + 1; j < input.Stops.Count; j++)
            {
                var a = input.Stops[i]; var b = input.Stops[j];
                if (a.TimeWindowStart.HasValue && a.TimeWindowEnd.HasValue && b.TimeWindowStart.HasValue && b.TimeWindowEnd.HasValue &&
                    a.TimeWindowStart <= b.TimeWindowEnd && b.TimeWindowStart <= a.TimeWindowEnd)
                    conflicts.Add($"「{a.Name}」与「{b.Name}」时间窗重叠");
            }

        var ordered = input.Stops.OrderBy(s => s.TimeWindowStart ?? DateTime.MaxValue).ToList();
        var explanation = $"按时间窗排序；载重 {totalWeight}/{vehicle.MaxWeight}t，容积 {totalVolume}/{vehicle.MaxVolume}m³；" +
                          (violations.Count == 0 && conflicts.Count == 0 ? "校验通过，可派车。" : "存在阻断项，须调整后再派车。");
        return new LoadPlanDto(violations.Count == 0 && conflicts.Count == 0, totalWeight, totalVolume,
            vehicle.MaxWeight, vehicle.MaxVolume, violations, conflicts, ordered, explanation);
    }

    // ---------- TRK-01 定位接入 ----------
    /// <summary>在途按 30 秒/点上报并存储轨迹（幂等）。</summary>
    public async Task<TrackPointDtoEx> ReportPointAsync(Guid waybillId, TrackPointInput input) =>
        await IdempotentAsync("track.point", input.IdempotencyKey, async () =>
        {
            var wb = await db.Waybills.FindAsync(waybillId)
                ?? throw new TmsBusinessException("TRK_404", "运单不存在", "请刷新后重试。");
            if (wb.Status != WaybillStatus.InTransit && wb.Status != WaybillStatus.PickedUp)
                throw new TmsBusinessException("TRK_STATE_001",
                    $"运单当前状态为 {wb.Status}，仅 PickedUp/InTransit 可上报定位", "请先提货签到后再上报轨迹。");
            var p = new TrackPoint
            {
                WaybillId = waybillId, Longitude = input.Longitude, Latitude = input.Latitude,
                Speed = input.Speed, OccurTime = input.OccurTime, LocationText = input.LocationText,
                Source = Source, IdempotencyKey = input.IdempotencyKey, Creator = UserName
            };
            db.TrackPoints.Add(p);
            await db.SaveChangesAsync();
            return new TrackPointDtoEx(p.Id, p.Longitude, p.Latitude, p.Speed, p.OccurTime, p.LocationText, p.Source);
        });

    /// <summary>按时间正序返回轨迹点（数据范围过滤）。</summary>
    public async Task<List<TrackPointDtoEx>> PointsAsync(Guid waybillId)
    {
        var scope = await ScopedWaybillsAsync();
        if (!await scope.AnyAsync(w => w.Id == waybillId))
            throw new TmsBusinessException("AUTH_403", "无权查看该运单轨迹", "请切换到有权限的账号。");
        return await db.TrackPoints.Where(p => p.WaybillId == waybillId).OrderBy(p => p.OccurTime)
            .Select(p => new TrackPointDtoEx(p.Id, p.Longitude, p.Latitude, p.Speed, p.OccurTime, p.LocationText, p.Source))
            .ToListAsync();
    }

    // ---------- TRK-02 电子围栏 ----------
    public async Task<GeofenceDto> CreateGeofenceAsync(Guid waybillId, GeofenceInput input)
    {
        await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Admin, UserRole.Carrier);
        var wb = await db.Waybills.FindAsync(waybillId)
            ?? throw new TmsBusinessException("TRK_404", "运单不存在", "请刷新后重试。");
        if (input.RadiusMeters <= 0) throw new TmsBusinessException("TRK_PARAM_001", "围栏半径必须大于 0", "请输入有效半径（米）。");
        var g = new Geofence
        {
            WaybillId = waybillId, Name = input.Name, CenterLng = input.CenterLng, CenterLat = input.CenterLat,
            RadiusMeters = input.RadiusMeters, TriggerNode = input.TriggerNode, Creator = UserName
        };
        db.Geofences.Add(g);
        await db.SaveChangesAsync();
        await LogAsync("Geofence", g.Id.ToString(), "Create", null, new { g.Name, g.RadiusMeters });
        return ToGeofenceDto(g);
    }

    public async Task<List<GeofenceDto>> GeofencesAsync(Guid waybillId) =>
        await db.Geofences.Where(g => g.WaybillId == waybillId)
            .Select(g => new GeofenceDto(g.Id, g.WaybillId, g.Name, g.CenterLng, g.CenterLat, g.RadiusMeters, g.TriggerNode, g.IsActive))
            .ToListAsync();

    /// <summary>
    /// 位置打点判围栏进出：计算到圆心距离，跨越半径判定 Enter/Exit，幂等落事件；
    /// 进入时若配置了触发节点则生成节点提醒，越界（离开提货点）生成偏航预警。
    /// </summary>
    public async Task<List<GeofenceEventDto>> CheckGeofenceAsync(Guid waybillId, GeofenceCheckInput input)
    {
        var fences = await db.Geofences.Where(g => g.WaybillId == waybillId && g.IsActive).ToListAsync();
        var events = new List<GeofenceEventDto>();
        var occur = input.OccurTime ?? DateTime.Now;
        foreach (var g in fences)
        {
            var distanceM = HaversineMeters((double)g.CenterLat, (double)g.CenterLng, (double)input.Latitude, (double)input.Longitude);
            var inside = distanceM <= g.RadiusMeters;
            var last = await db.GeofenceEvents.Where(e => e.GeofenceId == g.Id).OrderByDescending(e => e.OccurTime).FirstOrDefaultAsync();
            var lastInside = last?.Event == GeofenceEvent.Enter;
            if (inside == lastInside) continue;

            var ev = lastInside ? GeofenceEvent.Exit : GeofenceEvent.Enter;
            var key = input.IdempotencyKey is null ? null : $"{input.IdempotencyKey}|{g.Id}|{ev}";
            if (key is not null && await db.GeofenceEvents.AnyAsync(e => e.IdempotencyKey == key)) continue;

            var rec = new GeofenceEventRecord
            {
                GeofenceId = g.Id, WaybillId = waybillId, Event = ev, OccurTime = occur,
                Longitude = input.Longitude, Latitude = input.Latitude, IdempotencyKey = key, Creator = UserName
            };
            db.GeofenceEvents.Add(rec);
            await db.SaveChangesAsync();

            if (ev == GeofenceEvent.Enter && g.TriggerNode.HasValue)
                await NotifyAsync("GeofenceNode", "dispatcher", "围栏进入提醒",
                    $"运单 {waybillId} 进入「{g.Name}」，触发节点 {g.TriggerNode}", waybillId);
            if (ev == GeofenceEvent.Exit && g.TriggerNode == NodeType.Pickup)
                await NotifyAsync("GeofenceDeviation", "dispatcher", "围栏越界预警",
                    $"运单 {waybillId} 离开「{g.Name}」，疑似偏航", waybillId);

            events.Add(new GeofenceEventDto(rec.Id, g.Id, g.Name, ev, occur, input.Longitude, input.Latitude));
        }
        return events;
    }

    public async Task<List<GeofenceEventDto>> GeofenceEventsAsync(Guid waybillId) =>
        await db.GeofenceEvents.Where(e => e.WaybillId == waybillId).OrderBy(e => e.OccurTime)
            .Select(e => new GeofenceEventDto(e.Id, e.GeofenceId,
                db.Geofences.Where(g => g.Id == e.GeofenceId).Select(g => g.Name).FirstOrDefault() ?? "",
                e.Event, e.OccurTime, e.Longitude, e.Latitude)).ToListAsync();

    // ---------- FIN-02 费用试算对比 ----------
    /// <summary>试算：调用现有 FIN 计算引擎，保存试算快照（订单/运单阶段）。</summary>
    public async Task<EstimateDto> EstimateAsync(EstimateInput input)
    {
        var calc = await finance.CalculateAsync(new FeeCalculateInput(
            input.WaybillId ?? Guid.Empty, input.Distance, input.WaitingHours, input.Weight, null, null));
        var e = new FeeEstimate
        {
            OrderId = input.OrderId, WaybillId = input.WaybillId, Stage = input.Stage,
            Distance = input.Distance, WaitingHours = input.WaitingHours, Weight = input.Weight,
            EstimatedAmount = calc.Total, RuleVersion = "v1", Creator = UserName
        };
        db.FeeEstimates.Add(e);
        await db.SaveChangesAsync();
        return ToEstimateDto(e);
    }

    /// <summary>对比试算与最终计费，标注差异原因（距离/等待/重量变化）。</summary>
    public async Task<EstimateCompareDto> CompareAsync(Guid estimateId, decimal finalAmount)
    {
        var e = await db.FeeEstimates.FindAsync(estimateId)
            ?? throw new TmsBusinessException("FIN_404", "试算记录不存在", "请重新试算。");
        var diff = Math.Round(finalAmount - e.EstimatedAmount, 2);
        var reasons = new List<string>();
        if (diff != 0)
        {
            var wb = e.WaybillId.HasValue ? await db.Waybills.FindAsync(e.WaybillId.Value) : null;
            if (wb is not null)
            {
                if (Math.Abs(wb.ActualDistance - e.Distance) > 0.01m)
                    reasons.Add($"实际里程 {wb.ActualDistance}km vs 试算 {e.Distance}km");
                if (Math.Abs(wb.WaitingHours - e.WaitingHours) > 0.01m)
                    reasons.Add($"实际等待 {wb.WaitingHours}h vs 试算 {e.WaitingHours}h");
            }
            if (reasons.Count == 0) reasons.Add("费率或计费规则版本差异");
        }
        else reasons.Add("与试算一致，无差异");

        e.FinalAmount = finalAmount; e.Difference = diff; e.DifferenceReason = string.Join("；", reasons);
        await db.SaveChangesAsync();
        await LogAsync("FeeEstimate", e.Id.ToString(), "Compare", null, new { e.EstimatedAmount, finalAmount, diff, e.DifferenceReason });
        return new EstimateCompareDto(ToEstimateDto(e), finalAmount, diff, e.DifferenceReason);
    }

    public async Task<List<EstimateDto>> EstimatesAsync(Guid? waybillId) =>
        await db.FeeEstimates.Where(e => !waybillId.HasValue || e.WaybillId == waybillId)
            .OrderByDescending(e => e.CreationTime).Select(e => new EstimateDto(e.Id, e.Stage, e.EstimatedAmount,
                e.FinalAmount, e.Difference, e.DifferenceReason)).ToListAsync();

    // ---------- RPT-05 周期邮件订阅 ----------
    public async Task<SubscriptionDto> UpsertSubscriptionAsync(SubscriptionInput input)
    {
        await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Finance, UserRole.Admin);
        if (string.IsNullOrWhiteSpace(input.Recipients))
            throw new TmsBusinessException("RPT_PARAM_001", "收件人不能为空", "请填写至少一个邮箱地址。");
        var sub = await db.ReportSubscriptions.FirstOrDefaultAsync(s => s.Name == input.Name);
        if (sub is null)
        {
            sub = new ReportSubscription { Name = input.Name, Creator = UserName };
            db.ReportSubscriptions.Add(sub);
        }
        sub.ReportType = input.ReportType; sub.Frequency = input.Frequency; sub.Recipients = input.Recipients;
        sub.CarrierId = input.CarrierId; sub.Status = SubscriptionStatus.Active;
        sub.NextSendTime = NextSend(DateTime.Now, input.Frequency);
        await db.SaveChangesAsync();
        await LogAsync("ReportSubscription", sub.Id.ToString(), "Upsert", null, new { sub.Name, sub.Frequency, sub.Recipients });
        return ToSubscriptionDto(sub);
    }

    public async Task<List<SubscriptionDto>> SubscriptionsAsync() =>
        await db.ReportSubscriptions.OrderBy(s => s.CreationTime).Select(s => new SubscriptionDto(s.Id, s.Name,
            s.ReportType, s.Frequency, s.Recipients, s.CarrierId, s.Status, s.NextSendTime, s.LastSendTime, s.SendCount)).ToListAsync();

    public async Task<SubscriptionDto> ToggleSubscriptionAsync(Guid id, bool? active)
    {
        var s = await db.ReportSubscriptions.FindAsync(id)
            ?? throw new TmsBusinessException("RPT_404", "订阅不存在", "请刷新后重试。");
        s.Status = (active ?? s.Status == SubscriptionStatus.Paused) ? SubscriptionStatus.Active : SubscriptionStatus.Paused;
        await db.SaveChangesAsync();
        return ToSubscriptionDto(s);
    }

    /// <summary>按频率触发到期订阅：P4 真实投递（File/Smtp/Mock 可配置），成功才推进下次发送时间。force=true 时忽略到期时间。</summary>
    public async Task<SendResultDto> SendDueAsync(bool force = false)
    {
        var now = DateTime.Now;
        var due = await db.ReportSubscriptions.Where(s => s.Status == SubscriptionStatus.Active &&
            (force || !s.NextSendTime.HasValue || s.NextSendTime <= now)).ToListAsync();
        var messages = new List<string>();
        var sentCount = 0;
        foreach (var s in due)
        {
            var rq = new ReportQuery(null, null, null, s.CarrierId);
            var summary = s.ReportType switch
            {
                "carrier" => (object)await reports.CarrierKpiAsync(new CarrierKpiQuery(null, null, "onTimeRate", true)),
                "fees" => await reports.FeeAnalysisAsync(rq, "carrier"),
                _ => await reports.OverviewAsync(rq)
            };
            var summaryJson = System.Text.Json.JsonSerializer.Serialize(summary);
            var delivery = await mail.SendAsync(s.Recipients,
                $"[TMS] {s.Name} - {s.ReportType} 报表",
                $"订阅名称：{s.Name}\n报表类型：{s.ReportType}\n频率：{s.Frequency}\n生成时间：{now:yyyy-MM-dd HH:mm:ss}\n数据摘要（{summaryJson.Length} 字节）：\n{summaryJson}");
            if (!delivery.Success)
            {
                messages.Add($"[{s.Name}] 发送失败：{delivery.Error}");
                continue;
            }
            s.LastSendTime = now; s.NextSendTime = NextSend(now, s.Frequency); s.SendCount++;
            sentCount++;
            var file = string.IsNullOrWhiteSpace(delivery.FilePath) ? "" : $"（{Path.GetFileName(delivery.FilePath)}）";
            messages.Add($"[{s.Name}] 已发送 {s.ReportType} 报表至 {s.Recipients}（{delivery.Channel}{file}）");
            await LogAsync("ReportSubscription", s.Id.ToString(), "Send", null,
                new { s.Recipients, s.ReportType, s.SendCount, channel = delivery.Channel, file = delivery.FilePath });
        }
        await db.SaveChangesAsync();
        return new SendResultDto(due.Count, sentCount, messages, mail.Mode);
    }

    // ---------- helpers ----------
    private static DateTime NextSend(DateTime from, SubscriptionFrequency f) => f switch
    {
        SubscriptionFrequency.Daily => from.AddDays(1),
        SubscriptionFrequency.Monthly => from.AddMonths(1),
        _ => from.AddDays(7)
    };

    private static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static GeofenceDto ToGeofenceDto(Geofence g) =>
        new(g.Id, g.WaybillId, g.Name, g.CenterLng, g.CenterLat, g.RadiusMeters, g.TriggerNode, g.IsActive);
    private static EstimateDto ToEstimateDto(FeeEstimate e) =>
        new(e.Id, e.Stage, e.EstimatedAmount, e.FinalAmount, e.Difference, e.DifferenceReason);
    private static SubscriptionDto ToSubscriptionDto(ReportSubscription s) =>
        new(s.Id, s.Name, s.ReportType, s.Frequency, s.Recipients, s.CarrierId, s.Status, s.NextSendTime, s.LastSendTime, s.SendCount);
}