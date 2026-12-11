using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>
/// P2 M1（PRD V2.0 增补）：CAR-05 承运商绩效评分模型 + RPT-04 绩效排名看板。
/// 口径与 REP-02（ReportService.CarrierKpiAsync）保持一致，评分权重来自 TmsPerformance 配置。
/// </summary>
public class PerformanceService : TmsServiceBase
{
    private readonly ReportService reports;
    private readonly decimal wOnTime, wException, wPod;
    private readonly decimal gradeA, gradeB, gradeC;
    private readonly int podHours;

    public PerformanceService(TmsDbContext db, IHttpContextAccessor http, ReportService reports, IConfiguration config)
        : base(db, http)
    {
        this.reports = reports;
        var sec = config.GetSection("TmsPerformance");
        wOnTime = sec.GetValue<decimal>("WeightOnTime", 0.4m);
        wException = sec.GetValue<decimal>("WeightException", 0.3m);
        wPod = sec.GetValue<decimal>("WeightPod", 0.3m);
        gradeA = sec.GetValue<decimal>("GradeA", 90);
        gradeB = sec.GetValue<decimal>("GradeB", 80);
        gradeC = sec.GetValue<decimal>("GradeC", 70);
        podHours = sec.GetValue<int>("PodTimelyHours", 24);
    }

    public PerformanceRuleDto RulesAsync() =>
        new(wOnTime, wException, wPod, (int)gradeA, (int)gradeB, (int)gradeC, podHours, "v2.0");

    private async Task<bool> CanSeeAsync(Guid carrierId)
    {
        var name = UserName;
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == name && u.IsActive);
        if (user is null) return false;
        if (user.Role == UserRole.Carrier) return user.CarrierId == carrierId;
        return user.Role is UserRole.Dispatcher or UserRole.Admin or UserRole.Finance;
    }

    /// <summary>CAR-05 按区间重算并保存评分快照（同一承运商+区间+版本唯一，重复调用覆盖）。</summary>
    public async Task<List<PerformanceDto>> CalculateAsync(PerformanceQuery q)
    {
        await EnsurePermissionAsync(UserRole.Dispatcher, UserRole.Admin, UserRole.Finance);
        var from = q.From ?? DateTime.Now.AddDays(-30);
        var to = q.To ?? DateTime.Now;
        var kpis = await reports.CarrierKpiAsync(new CarrierKpiQuery(from, to, "onTimeRate", true));
        var dbCarriers = await db.Carriers.ToDictionaryAsync(c => c.Id);
        var wbs = await db.Waybills.Where(w => w.CreationTime >= from && w.CreationTime <= to).ToListAsync();
        var result = new List<PerformanceDto>();
        foreach (var k in kpis)
        {
            if (q.CarrierId.HasValue && q.CarrierId.Value != k.CarrierId) continue;
            if (!await CanSeeAsync(k.CarrierId)) continue;
            var group = wbs.Where(w => w.CarrierId == k.CarrierId).ToList();
            var signed = group.Where(w => w.SignedTime.HasValue).ToList();
            var podTimely = signed.Count(w => w.PodTime.HasValue && w.PodTime <= w.SignedTime!.Value.AddHours(podHours));
            var podRate = signed.Count == 0 ? 0 : Math.Round((decimal)podTimely / signed.Count * 100, 1);
            var sOnTime = Math.Round(k.OnTimeRate * wOnTime, 1);
            var sException = Math.Round((100 - k.ExceptionRate) * wException, 1);
            var sPod = Math.Round(podRate * wPod, 1);
            var score = Math.Round(sOnTime + sException + sPod, 1);
            var grade = score >= gradeA ? PerformanceGrade.A : score >= gradeB ? PerformanceGrade.B : score >= gradeC ? PerformanceGrade.C : PerformanceGrade.D;
            var explanation = $"准时率 {k.OnTimeRate}%×{wOnTime}={sOnTime}；异常率(100-{k.ExceptionRate})%×{wException}={sException}；" +
                              $"回单及时率 {podRate}%×{wPod}={sPod}；合计 {score}，等级 {grade}（口径 v2.0）";
            var name = dbCarriers.TryGetValue(k.CarrierId, out var c) ? c.Name : "—";
            var snap = await db.CarrierPerformances.FirstOrDefaultAsync(p =>
                p.CarrierId == k.CarrierId && p.PeriodStart == from && p.PeriodEnd == to && p.RuleVersion == "v2.0");
            if (snap is null)
            {
                snap = new CarrierPerformance { CarrierId = k.CarrierId, PeriodStart = from, PeriodEnd = to, Creator = UserName };
                db.CarrierPerformances.Add(snap);
            }
            snap.WaybillCount = group.Count;
            snap.OnTimeRate = k.OnTimeRate; snap.ExceptionRate = k.ExceptionRate; snap.PodTimelyRate = podRate;
            snap.Score = score; snap.Grade = grade; snap.Explanation = explanation; snap.RuleVersion = "v2.0";
            snap.LastModificationTime = DateTime.Now; snap.LastModifier = UserName;
            result.Add(new PerformanceDto(k.CarrierId, name, group.Count, k.OnTimeRate, k.ExceptionRate, podRate,
                score, grade, explanation, "v2.0"));
        }
        await db.SaveChangesAsync();
        await LogAsync("CarrierPerformance", "batch", "Calculate", null, new { from, to, count = result.Count });
        return result;
    }

    /// <summary>RPT-04 排名：优先读取最近一次快照（无快照实时计算），按评分/指标排序。</summary>
    public async Task<List<PerformanceDto>> RankingAsync(PerformanceQuery q)
    {
        var from = q.From ?? DateTime.Now.AddDays(-30);
        var to = q.To ?? DateTime.Now;
        var snaps = await db.CarrierPerformances
            .Where(p => p.PeriodStart == from && p.PeriodEnd == to && p.RuleVersion == "v2.0")
            .ToListAsync();
        var carriers = await db.Carriers.ToDictionaryAsync(c => c.Id);
        var visible = new List<PerformanceDto>();
        foreach (var p in snaps)
        {
            if (q.CarrierId.HasValue && q.CarrierId.Value != p.CarrierId) continue;
            if (!await CanSeeAsync(p.CarrierId)) continue;
            visible.Add(new PerformanceDto(p.CarrierId, carriers.TryGetValue(p.CarrierId, out var c) ? c.Name : "—",
                p.WaybillCount, p.OnTimeRate, p.ExceptionRate, p.PodTimelyRate, p.Score, p.Grade,
                p.Explanation, p.RuleVersion));
        }
        if (visible.Count == 0) visible = await CalculateForReadAsync(q, from, to);
        visible = (q.SortBy?.ToLowerInvariant(), q.Desc) switch
        {
            ("ontimerate", true) => visible.OrderByDescending(x => x.OnTimeRate).ThenByDescending(x => x.WaybillCount).ToList(),
            ("ontimerate", _) => visible.OrderBy(x => x.OnTimeRate).ToList(),
            ("exceptionrate", true) => visible.OrderByDescending(x => x.ExceptionRate).ToList(),
            ("exceptionrate", _) => visible.OrderBy(x => x.ExceptionRate).ToList(),
            ("podtimelyrate", true) => visible.OrderByDescending(x => x.PodTimelyRate).ToList(),
            ("podtimelyrate", _) => visible.OrderBy(x => x.PodTimelyRate).ToList(),
            (_, true) => visible.OrderByDescending(x => x.Score).ThenByDescending(x => x.WaybillCount).ToList(),
            _ => visible.OrderBy(x => x.Score).ToList()
        };
        return visible;
    }

    private async Task<List<PerformanceDto>> CalculateForReadAsync(PerformanceQuery q, DateTime from, DateTime to)
    {
        // 只读口径：不写快照。统计员/管理员首次查询也能看到结果。
        var kpis = await reports.CarrierKpiAsync(new CarrierKpiQuery(from, to, "onTimeRate", true));
        var carriers = await db.Carriers.ToDictionaryAsync(c => c.Id);
        var wbs = await db.Waybills.Where(w => w.CreationTime >= from && w.CreationTime <= to).ToListAsync();
        var list = new List<PerformanceDto>();
        foreach (var k in kpis)
        {
            if (q.CarrierId.HasValue && q.CarrierId.Value != k.CarrierId) continue;
            if (!await CanSeeAsync(k.CarrierId)) continue;
            var group = wbs.Where(w => w.CarrierId == k.CarrierId).ToList();
            var signed = group.Where(w => w.SignedTime.HasValue).ToList();
            var timely = signed.Count(w => w.PodTime.HasValue && w.PodTime <= w.SignedTime!.Value.AddHours(podHours));
            var podRate = signed.Count == 0 ? 0 : Math.Round((decimal)timely / signed.Count * 100, 1);
            var sOnTime = Math.Round(k.OnTimeRate * wOnTime, 1);
            var sException = Math.Round((100 - k.ExceptionRate) * wException, 1);
            var sPod = Math.Round(podRate * wPod, 1);
            var score = Math.Round(sOnTime + sException + sPod, 1);
            var grade = score >= gradeA ? PerformanceGrade.A : score >= gradeB ? PerformanceGrade.B : score >= gradeC ? PerformanceGrade.C : PerformanceGrade.D;
            list.Add(new PerformanceDto(k.CarrierId, carriers.TryGetValue(k.CarrierId, out var c) ? c.Name : "—",
                group.Count, k.OnTimeRate, k.ExceptionRate, podRate, score, grade,
                $"准时率 {k.OnTimeRate}%×{wOnTime}={sOnTime}；异常率(100-{k.ExceptionRate})%×{wException}={sException}；回单及时率 {podRate}%×{wPod}={sPod}；合计 {score}", "v2.0"));
        }
        return list;
    }

    /// <summary>CAR-05 评分口径解释（可解释性）。</summary>
    public async Task<PerformanceDto?> ExplainAsync(Guid carrierId, DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.Now.AddDays(-30); var t = to ?? DateTime.Now;
        var list = await RankingAsync(new PerformanceQuery(f, t, carrierId, "score", true));
        return list.FirstOrDefault();
    }

    /// <summary>RPT-04 CSV 导出（UTF-8 BOM）。</summary>
    public async Task<object> ExportAsync(PerformanceQuery q)
    {
        var rows = await RankingAsync(q);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "排名", "承运商", "运单量", "准时率(%)", "异常率(%)", "回单及时率(%)", "综合评分", "等级", "口径说明" }.Select(Csv)));
        for (var i = 0; i < rows.Count; i++)
        {
            var x = rows[i];
            sb.AppendLine(string.Join(",", new[] { (i + 1).ToString(), x.CarrierName, x.WaybillCount.ToString(),
                x.OnTimeRate.ToString(), x.ExceptionRate.ToString(), x.PodTimelyRate.ToString(),
                x.Score.ToString(), x.Grade.ToString(), x.Explanation }.Select(Csv)));
        }
        await LogAsync("CarrierPerformance", "export", "Export", null, new { rows.Count });
        return new { fileName = $"tms-performance-{DateTime.Now:yyyyMMdd}.csv", content = "\uFEFF" + sb.ToString(), contentType = "text/csv" };
    }

    private static string Csv(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
}
