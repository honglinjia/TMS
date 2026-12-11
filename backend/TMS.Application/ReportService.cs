using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>PRD V1.5 增补：REP-01~04 报表看板增强。口径依赖业务口径草案 §1/§4/§5。</summary>
public class ReportService : TmsServiceBase
{
    public ReportService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    private static DateTime StartOf(DateTime? from, DateTime? to) => from ?? DateTime.Now.AddDays(-30);
    private static DateTime EndOf(DateTime? to) => to ?? DateTime.Now;

    private IQueryable<Waybill> ScopedWb(DateTime from, DateTime to, Guid? carrierId)
    {
        var q = db.Waybills.Where(w => w.CreationTime >= from && w.CreationTime <= to);
        if (carrierId.HasValue) q = q.Where(w => w.CarrierId == carrierId.Value);
        // 数据范围（口径草案 §5）：carrier/driver/customer 仅本范围
        var role = http.HttpContext?.Request.Headers["X-User-Id"].FirstOrDefault();
        var user = db.Users.FirstOrDefaultAsync(u => u.UserName == role && u.IsActive).GetAwaiter().GetResult();
        if (user is not null)
        {
            if (user.Role == UserRole.Carrier) q = q.Where(w => w.CarrierId == user.CarrierId);
            else if (user.Role == UserRole.Driver) q = q.Where(w => w.DriverId != null && db.Drivers.Any(d => d.Id == w.DriverId && d.UserId == user.Id));
            else if (user.Role == UserRole.Customer) q = q.Where(w => db.Orders.Any(o => o.Id == w.OrderId && o.Creator == user.UserName));
        }
        return q;
    }

    /// <summary>REP-01 运营总览：指标与趋势。准时=签收时间≤计划到达时间（口径 §1）。</summary>
    public async Task<OverviewDto> OverviewAsync(ReportQuery q)
    {
        var from = StartOf(q.From, q.To); var to = EndOf(q.To);
        var orders = await ScopedOrdersAsync();
        var orderCount = await orders.CountAsync(o => o.CreationTime >= from && o.CreationTime <= to);
        var wbs = await ScopedWb(from, to, q.CarrierId).ToListAsync();
        var signed = wbs.Where(w => w.SignedTime.HasValue).ToList();
        var onTime = signed.Count(w => w.SignedTime <= w.PlannedArrivalTime);
        var onTimeRate = signed.Count == 0 ? 0 : Math.Round((decimal)onTime / signed.Count * 100, 1);
        var exWb = await db.Exceptions.Where(e => wbs.Select(w => w.Id).Contains(e.WaybillId)).Select(e => e.WaybillId).Distinct().CountAsync();
        var exRate = wbs.Count == 0 ? 0 : Math.Round((decimal)exWb / wbs.Count * 100, 1);
        var wbIds = wbs.Select(w => w.Id).ToList();
        var totalAmount = Math.Round(await db.FeeDetails.Where(f => wbIds.Contains(f.WaybillId)).SumAsync(f => f.Amount), 2);
        var trend = wbs.GroupBy(w => w.CreationTime.ToString("yyyy-MM-dd"))
            .OrderBy(g => g.Key)
            .Select(g => (object)new { date = g.Key, count = g.Count() }).ToList();
        return new OverviewDto(orderCount, wbs.Count, onTimeRate, exRate, totalAmount, trend, $"{from:yyyy-MM-dd} ~ {to:yyyy-MM-dd}");
    }

    /// <summary>REP-02 承运商履约 KPI。平均履约时长=签收−提货（小时，1 位小数）。</summary>
    public async Task<List<CarrierKpiDto>> CarrierKpiAsync(CarrierKpiQuery q)
    {
        var from = StartOf(q.From, q.To); var to = EndOf(q.To);
        var wbs = await ScopedWb(from, to, null).ToListAsync();
        var list = new List<CarrierKpiDto>();
        foreach (var g in wbs.GroupBy(w => w.CarrierId))
        {
            var carrier = await db.Carriers.FindAsync(g.Key);
            var group = g.ToList();
            var signed = group.Where(w => w.SignedTime.HasValue).ToList();
            var onTime = signed.Count(w => w.SignedTime <= w.PlannedArrivalTime);
            var rate = signed.Count == 0 ? 0 : Math.Round((decimal)onTime / signed.Count * 100, 1);
            var exCount = await db.Exceptions.CountAsync(e => group.Select(w => w.Id).Contains(e.WaybillId));
            var exRate = group.Count == 0 ? 0 : Math.Round((decimal)exCount / group.Count * 100, 1);
            var durations = signed.Where(w => w.PickedUpTime.HasValue)
                .Select(w => (decimal)(w.SignedTime!.Value - w.PickedUpTime!.Value).TotalHours).ToList();
            var avg = durations.Count == 0 ? 0 : Math.Round(durations.Average(), 1);
            list.Add(new CarrierKpiDto(g.Key, carrier?.Name ?? "—", group.Count, rate, exRate, avg));
        }
        list = (q.SortBy?.ToLowerInvariant(), q.Desc) switch
        {
            ("ontimerate", true) => list.OrderByDescending(x => x.OnTimeRate).ToList(),
            ("ontimerate", _) => list.OrderBy(x => x.OnTimeRate).ToList(),
            ("exceptionrate", true) => list.OrderByDescending(x => x.ExceptionRate).ToList(),
            ("exceptionrate", _) => list.OrderBy(x => x.ExceptionRate).ToList(),
            ("waybillcount", true) => list.OrderByDescending(x => x.WaybillCount).ToList(),
            ("waybillcount", _) => list.OrderBy(x => x.WaybillCount).ToList(),
            ("avgduration", true) => list.OrderByDescending(x => x.AvgDurationHours).ToList(),
            ("avgduration", _) => list.OrderBy(x => x.AvgDurationHours).ToList(),
            _ => list.OrderByDescending(x => x.OnTimeRate).ToList()
        };
        return list;
    }

    /// <summary>REP-03 费用分析：按承运商/车型/时间维度聚合，金额 2 位、占比 1 位。</summary>
    public async Task<List<FeeAnalysisDto>> FeeAnalysisAsync(ReportQuery q, string dimension = "carrier")
    {
        var from = StartOf(q.From, q.To); var to = EndOf(q.To);
        var wbs = await ScopedWb(from, to, q.CarrierId).ToListAsync();
        var wbMap = wbs.ToDictionary(w => w.Id);
        var fees = await db.FeeDetails.Where(f => wbMap.Keys.Contains(f.WaybillId)).ToListAsync();
        var total = fees.Sum(f => f.Amount);
        var carrierNames = await db.Carriers.ToDictionaryAsync(c => c.Id, c => c.Name);
        var groups = dimension switch
        {
            "month" => fees.GroupBy(f => f.CreationTime.ToString("yyyy-MM"))
                .Select(g => new { Key = g.Key, Amount = g.Sum(f => f.Amount) }).ToList(),
            _ => fees.GroupBy(f => wbMap[f.WaybillId].CarrierId)
                .Select(g => new { Key = carrierNames.TryGetValue(g.Key, out var n) ? n : "—", Amount = g.Sum(f => f.Amount) }).ToList()
        };
        return groups.Select(g => new FeeAnalysisDto(dimension, g.Key, Math.Round(g.Amount, 2),
            total == 0 ? 0 : Math.Round(g.Amount / total * 100, 1))).ToList();
    }

    /// <summary>REP-04 CSV 导出（UTF-8 BOM）。</summary>
    public async Task<object> ExportAsync(string type, ReportQuery q, CarrierKpiQuery? kq = null)
    {
        var rows = new List<string[]>();
        var sb = new System.Text.StringBuilder();
        if (type == "carriers")
        {
            rows.Add(new[] { "承运商", "运单量", "准时率(%)", "异常率(%)", "平均履约时长(h)" });
            foreach (var x in await CarrierKpiAsync(kq ?? new CarrierKpiQuery(q.From, q.To)))
                rows.Add(new[] { x.CarrierName, x.WaybillCount.ToString(), x.OnTimeRate.ToString(), x.ExceptionRate.ToString(), x.AvgDurationHours.ToString() });
        }
        else if (type == "fees")
        {
            rows.Add(new[] { "维度", "分类", "金额(元)", "占比(%)" });
            foreach (var x in await FeeAnalysisAsync(q, q.CarrierId.HasValue ? "carrier" : "month"))
                rows.Add(new[] { x.Dimension, x.Key, x.Amount.ToString(), x.Percent.ToString() });
        }
        else
        {
            var o = await OverviewAsync(q);
            rows.Add(new[] { "指标", "值" });
            rows.Add(new[] { "订单量", o.OrderCount.ToString() }); rows.Add(new[] { "运单量", o.WaybillCount.ToString() });
            rows.Add(new[] { "准时送达率(%)", o.OnTimeRate.ToString() }); rows.Add(new[] { "异常率(%)", o.ExceptionRate.ToString() });
            rows.Add(new[] { "费用总额(元)", o.TotalAmount.ToString() }); rows.Add(new[] { "统计区间", o.RangeLabel });
        }
        foreach (var row in rows) sb.AppendLine(string.Join(",", row.Select(Csv)));
        return new { fileName = $"tms-report-{type}-{DateTime.Now:yyyyMMdd}.csv", content = "\uFEFF" + sb.ToString(), contentType = "text/csv" };
    }

    private static string Csv(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";

    private async Task LogReportAsync(string type) =>
        await LogAsync("Report", type, "ReportQuery", null, new { type, user = UserName });
}
