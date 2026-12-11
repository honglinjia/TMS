using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>
/// P2 M3（PRD V2.0 增补）：SCH-01 多目标派车优化建议 + SCH-02 人工采纳。
/// 建议不自动派车；采纳时复用 DIS-03 的完整资质/状态机校验与幂等。
/// </summary>
public class SchedulingService : TmsServiceBase
{
    private readonly DispatchService dispatch;
    private readonly MapService map;
    private readonly bool useRealRoute;

    public SchedulingService(TmsDbContext db, IHttpContextAccessor http, DispatchService dispatch,
        MapService map, IConfiguration config) : base(db, http)
    {
        this.dispatch = dispatch;
        this.map = map;
        useRealRoute = bool.TryParse(config["TmsMap:UseRealRoute"], out var r) && r;
    }

    private static decimal Weight(decimal? v, decimal fallback) => v ?? fallback;

    private static void ValidateWeights(decimal c, decimal t, decimal r)
    {
        if (c < 0 || t < 0 || r < 0 || Math.Abs(c + t + r - 1m) > 0.0001m)
            throw new TmsBusinessException("SCH_PARAM_001", "三项权重之和必须为 1 且均非负", "请检查成本/时效/可靠性权重后重试。");
    }

    /// <summary>SCH-01 生成建议：候选项严格按 DIS-02 的资质/容量过滤，再按三目标加权评分。</summary>
    public Task<SuggestionDto> SuggestAsync(ScheduleSuggestInput input) =>
        IdempotentAsync("schedule.suggest", input.IdempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Admin);
            var wc = Weight(input.WeightCost, 0.4m); var wt = Weight(input.WeightTime, 0.3m); var wr = Weight(input.WeightReliability, 0.3m);
            ValidateWeights(wc, wt, wr);
            var order = await db.Orders.FindAsync(input.OrderId)
                ?? throw new TmsBusinessException("DIS_404", "订单不存在", "请刷新运单池后重试。");
            if (order.Status != OrderStatus.Approved)
                throw new TmsBusinessException("DIS_STATE_001", "仅已审核订单可生成派车建议", "请先完成订单审核。");
            if (await db.Waybills.AnyAsync(w => w.OrderId == input.OrderId && w.Status != WaybillStatus.Cancelled))
                throw new TmsBusinessException("DIS_DUP_001", "该订单已派车", "请勿重复派车；如需更换运力请走改派。");

            // P3：里程按订单起终点计算一次；真实路径失败时回退稳定估算，保证可复现。
            var route = useRealRoute
                ? await map.DriveRouteAsync(order.PickupAddress, order.DeliveryAddress)
                : null;
            var distance = route?.DistanceKm ?? StableDistance(order.PickupAddress, order.DeliveryAddress);
            var hours = Math.Round(distance / 60m + 1m, 1);
            var routeSource = route?.Real == true ? "tianditu-drive" : "stable-estimate";

            var carriers = await db.Carriers.ToDictionaryAsync(c => c.Id);
            var vehicles = await db.Vehicles.Where(v => v.IsAvailable).ToListAsync();
            var candidates = new List<CandidateDto>();
            var priceHours = new List<(Guid VehicleId, decimal price, decimal hours)>();
            foreach (var v in vehicles)
            {
                if (!carriers.TryGetValue(v.CarrierId, out var c)) continue;
                if (c.Status != CarrierStatus.Active || c.LicenseExpiry < DateTime.Now) continue;
                if (v.InspectionExpiry < DateTime.Now || v.InsuranceExpiry < DateTime.Now) continue;
                if (v.MaxWeight < order.Weight || v.MaxVolume < order.Volume) continue;
                if (!c.AllowedVehicleTypes.Contains(order.VehicleType)) continue;

                var price = Math.Round(c.BasePrice * Math.Max(order.ReferenceRate, order.Weight * 300), 2);
                var reliability = c.OnTimeRate * 100m;
                candidates.Add(new CandidateDto(c.Id, c.Name, v.Id, v.PlateNo, price, 0, 0, Math.Round(reliability, 1), 0,
                    $"资质有效；载重 {v.MaxWeight}t/容积 {v.MaxVolume}m³ 满足；预估 {hours}h（{distance}km，里程来源 {routeSource}）"));
                // 附加内部字段：通过并行列表保存价格与时长
                priceHours.Add((v.Id, price, hours));
            }
            if (candidates.Count == 0)
                throw new TmsBusinessException("SCH_404", "无满足条件的候选运力", "请放宽条件或补充可用车辆。");

            var minPrice = priceHours.Min(x => x.price); var maxHours = priceHours.Max(x => x.hours); var minHours = priceHours.Min(x => x.hours);
            var scored = new List<CandidateDto>();
            foreach (var c in candidates)
            {
                var ph = priceHours.First(x => x.VehicleId == c.VehicleId);
                var costScore = Math.Round(minPrice / ph.price * 100m, 1);
                var timeScore = maxHours == minHours ? 100m : Math.Round((maxHours - ph.hours) / (maxHours - minHours) * 100m, 1);
                var score = Math.Round(costScore * wc + timeScore * wt + c.ReliabilityScore * wr, 1);
                scored.Add(c with { CostScore = costScore, TimeScore = timeScore, Score = score,
                    Reason = c.Reason + $"；成本分 {costScore}×{wc} + 时效分 {timeScore}×{wt} + 可靠性分 {c.ReliabilityScore}×{wr} = {score}" });
            }
            scored = scored.OrderByDescending(x => x.Score).ThenBy(x => x.Price).ToList();
            var suggest = new DispatchSuggestion
            {
                OrderId = input.OrderId, SuggestionNo = NextNo("SUG", Guid.NewGuid()),
                CandidatesJson = System.Text.Json.JsonSerializer.Serialize(scored),
                RecommendedCarrierId = scored[0].CarrierId, RecommendedVehicleId = scored[0].VehicleId,
                WeightCost = wc, WeightTime = wt, WeightReliability = wr,
                Explanation = $"权重 成本 {wc} / 时效 {wt} / 可靠性 {wr}；推荐 {scored[0].CarrierName}（{scored[0].PlateNo}，评分 {scored[0].Score}）；里程 {distance}km（{routeSource}）",
                IdempotencyKey = input.IdempotencyKey, Creator = UserName
            };
            db.DispatchSuggestions.Add(suggest);
            await db.SaveChangesAsync();
            await LogAsync("DispatchSuggestion", suggest.Id.ToString(), "Suggest", null,
                new { suggest.SuggestionNo, suggest.RecommendedCarrierId, scored.Count });
            return ToDto(suggest, scored);
        });

    /// <summary>SCH-02 采纳建议：走 DIS-03 派车，资质/状态机/幂等均不绕过。</summary>
    public Task<Waybill> AdoptAsync(Guid suggestionId, DispatchInput input) =>
        IdempotentAsync("schedule.adopt", input.IdempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Admin);
            var s = await db.DispatchSuggestions.FindAsync(suggestionId)
                ?? throw new TmsBusinessException("SCH_404", "建议不存在", "请刷新后重试。");
            if (s.Adopted)
                throw new TmsBusinessException("SCH_DUP_001", "该建议已采纳", "请勿重复采纳。");
            var candidates = System.Text.Json.JsonSerializer.Deserialize<List<CandidateDto>>(s.CandidatesJson) ?? new();
            if (!candidates.Any(c => c.CarrierId == input.CarrierId && c.VehicleId == input.VehicleId))
                throw new TmsBusinessException("SCH_PARAM_002", "所选运力不在建议候选项中", "请选择建议列表中的承运商与车辆。");
            var wb = await dispatch.DispatchAsync(s.OrderId, input);
            s.Adopted = true; s.LastModificationTime = DateTime.Now; s.LastModifier = UserName;
            await LogAsync("DispatchSuggestion", s.Id.ToString(), "Adopt", null, new { wb.WaybillNo, input.CarrierId, input.VehicleId });
            await db.SaveChangesAsync();
            return wb;
        });

    public async Task<List<SuggestionDto>> SuggestionsAsync()
    {
        var list = await db.DispatchSuggestions.OrderByDescending(s => s.CreationTime).ToListAsync();
        return list.Select(s => ToDto(s, System.Text.Json.JsonSerializer.Deserialize<List<CandidateDto>>(s.CandidatesJson) ?? new())).ToList();
    }

    private static SuggestionDto ToDto(DispatchSuggestion s, List<CandidateDto> candidates) =>
        new(s.Id, s.SuggestionNo, s.OrderId, candidates,
            candidates.FirstOrDefault(c => c.CarrierId == s.RecommendedCarrierId && c.VehicleId == s.RecommendedVehicleId),
            s.WeightCost, s.WeightTime, s.WeightReliability, s.Explanation, s.Adopted);

    /// <summary>稳定距离：同名起终点始终得到相同值，保证演示可复现；无真实路径服务时的口径。</summary>
    private static decimal StableDistance(string from, string to)
    {
        var text = from + "→" + to;
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return 30 + hash[0] % 171; // 30~200 km
    }
}
