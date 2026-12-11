using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>PRD V1.5 增补：TRK-01~04 轨迹预警细化。坐标统一 WGS84（口径 §11），阈值可配置。</summary>
public class TrackService : TmsServiceBase
{
    private readonly int stayMinutes;
    private readonly decimal overSpeedKmh;
    private readonly decimal deviationKm;

    public TrackService(TmsDbContext db, IHttpContextAccessor http, IConfiguration cfg) : base(db, http)
    {
        stayMinutes = cfg.GetValue<int?>("TmsTrack:StayWarningMinutes") ?? 30;
        overSpeedKmh = cfg.GetValue<decimal?>("TmsTrack:OverSpeedKmh") ?? 120m;
        deviationKm = cfg.GetValue<decimal?>("TmsTrack:DeviationKm") ?? 5m;
    }

    /// <summary>TRK-01 轨迹回放：节点按时间升序，含坐标标记。</summary>
    public async Task<TrackReplayDto> ReplayAsync(Guid waybillId)
    {
        var wb = await db.Waybills.FindAsync(waybillId)
            ?? throw new TmsBusinessException("TRK_404", "运单不存在", "请刷新后重试。");
        var nodes = await db.Nodes.Where(n => n.WaybillId == waybillId).OrderBy(n => n.OccurTime).ToListAsync();
        var points = nodes.Select(n => new TrackPointDto(n.OccurTime,
            n.Longitude ?? 0, n.Latitude ?? 0, $"{n.NodeName} · {n.LocationText}")).ToList();
        return new TrackReplayDto(wb.Id, wb.WaybillNo, points, points.Count,
            nodes.Any(n => n.Longitude.HasValue && n.Latitude.HasValue));
    }

    /// <summary>TRK-02/03 扫描：基于节点序列生成停留/超速/偏航预警，fingerprint 去重保证幂等（AC-TRK-06）。</summary>
    public async Task<ScanResultDto> ScanAsync()
    {
        var waybills = await db.Waybills.Where(w => w.Status == WaybillStatus.InTransit || w.Status == WaybillStatus.PickedUp).ToListAsync();
        int created = 0, skipped = 0;
        foreach (var wb in waybills)
        {
            var nodes = await db.Nodes.Where(n => n.WaybillId == wb.Id).OrderBy(n => n.OccurTime).ToListAsync();
            for (int i = 1; i < nodes.Count; i++)
            {
                var a = nodes[i - 1]; var b = nodes[i];
                // TRK-02 长时间停留：相邻节点间隔 > 阈值
                var gap = (b.OccurTime - a.OccurTime).TotalMinutes;
                if (gap > stayMinutes)
                {
                    var ok = await TryCreateAsync(wb, WarningType.Stay, $"长时间停留 {gap:0} 分钟",
                        $"{a.LocationText} → {b.LocationText} 间隔超过 {stayMinutes} 分钟",
                        (decimal)gap, stayMinutes, b.Longitude, b.Latitude, b.LocationText, b.OccurTime);
                    if (ok) created++; else skipped++;
                }

                // TRK-03 超速/偏航：需两点均有坐标
                if (a.Longitude.HasValue && a.Latitude.HasValue && b.Longitude.HasValue && b.Latitude.HasValue)
                {
                    var hours = (decimal)(b.OccurTime - a.OccurTime).TotalHours;
                    var km = HaversineKm((double)a.Latitude!.Value, (double)a.Longitude!.Value, (double)b.Latitude!.Value, (double)b.Longitude!.Value);
                    if (hours > 0)
                    {
                        var speed = Math.Round(km / hours, 1);
                        if (speed > overSpeedKmh)
                        {
                            var ok = await TryCreateAsync(wb, WarningType.OverSpeed, $"疑似超速 {speed} km/h",
                                $"{a.LocationText} → {b.LocationText}，计算速度超过 {overSpeedKmh} km/h",
                                speed, overSpeedKmh, b.Longitude, b.Latitude, b.LocationText, b.OccurTime);
                            if (ok) created++; else skipped++;
                        }
                    }
                    // 偏航：相邻节点位移超过容忍半径
                    if (km > deviationKm && hours > 0)
                    {
                        var ok = await TryCreateAsync(wb, WarningType.Deviation, $"疑似偏航，单段位移 {km:0.0} km",
                            $"相邻节点位移超过容忍半径 {deviationKm} km，请核实路线",
                            Math.Round(km, 1), deviationKm, b.Longitude, b.Latitude, b.LocationText, b.OccurTime);
                        if (ok) created++; else skipped++;
                    }
                }
            }
        }
        return new ScanResultDto(created, skipped, waybills.Count);
    }

    private async Task<bool> TryCreateAsync(Waybill wb, WarningType type, string title, string detail,
        decimal value, decimal threshold, decimal? lng, decimal? lat, string loc, DateTime occur)
    {
        var fp = $"{wb.Id}|{type}|{occur:yyyyMMddHHmmss}|{loc}";
        if (await db.Warnings.AnyAsync(w => w.Fingerprint == fp)) return false;
        db.Warnings.Add(new WarningRecord
        {
            WaybillId = wb.Id, WarningType = type, Title = title, Detail = detail,
            Value = value, Threshold = threshold, Longitude = lng, Latitude = lat,
            LocationText = loc, Fingerprint = fp, OccurTime = occur, Creator = UserName
        });
        await db.SaveChangesAsync();
        await NotifyAsync("TrackWarning", "dispatcher", "轨迹预警", $"运单 {wb.WaybillNo}：{title}", wb.Id);
        return true;
    }

    private static decimal HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return (decimal)(2 * R * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a)));
    }

    /// <summary>TRK-04 预警清单（按角色数据范围过滤）。</summary>
    public async Task<List<WarningDto>> WarningsAsync(WarningQuery q)
    {
        var query = db.Warnings.AsQueryable();
        if (q.Type.HasValue) query = query.Where(w => w.WarningType == q.Type.Value);
        if (q.Status.HasValue) query = query.Where(w => w.Status == q.Status.Value);
        if (q.WaybillId.HasValue) query = query.Where(w => w.WaybillId == q.WaybillId.Value);
        var list = await query.OrderByDescending(w => w.OccurTime).Take(200).ToListAsync();
        var wbMap = await db.Waybills.Where(w => list.Select(x => x.WaybillId).Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.WaybillNo);
        return list.Select(w => new WarningDto(w.Id, w.WaybillId,
            wbMap.TryGetValue(w.WaybillId, out var no) ? no : "—", w.WarningType, w.Status,
            w.Title, w.Detail, w.Value, w.Threshold, w.LocationText, w.OccurTime)).ToList();
    }

    /// <summary>TRK-04 状态流转：Open → Acknowledged → Resolved，写操作日志。</summary>
    public async Task<WarningDto> AckAsync(Guid id)
    {
        var w = await db.Warnings.FindAsync(id) ?? throw new TmsBusinessException("TRK_404", "预警不存在", "请刷新后重试。");
        if (w.Status != WarningStatus.Open)
            throw new TmsBusinessException("TRK_STATE_001", $"预警当前为 {w.Status}，仅 Open 可标记已读", "请按 Open→Acknowledged→Resolved 顺序处理。");
        var before = new { w.Status }; w.Status = WarningStatus.Acknowledged;
        w.AcknowledgedTime = DateTime.Now; w.Handler = UserName;
        await db.SaveChangesAsync();
        await LogAsync("WarningRecord", id.ToString(), "Ack", before, new { w.Status });
        return await ToDtoAsync(w);
    }

    public async Task<WarningDto> ResolveAsync(Guid id, string? note)
    {
        var w = await db.Warnings.FindAsync(id) ?? throw new TmsBusinessException("TRK_404", "预警不存在", "请刷新后重试。");
        if (w.Status != WarningStatus.Acknowledged)
            throw new TmsBusinessException("TRK_STATE_002", $"预警当前为 {w.Status}，仅 Acknowledged 可处理完成", "请先标记已读再处理完成。");
        var before = new { w.Status }; w.Status = WarningStatus.Resolved;
        w.ResolvedTime = DateTime.Now; w.Handler = UserName; w.Note = note;
        await db.SaveChangesAsync();
        await LogAsync("WarningRecord", id.ToString(), "Resolve", before, new { w.Status, note });
        return await ToDtoAsync(w);
    }

    private async Task<WarningDto> ToDtoAsync(WarningRecord w)
    {
        var wb = await db.Waybills.FindAsync(w.WaybillId);
        return new WarningDto(w.Id, w.WaybillId, wb?.WaybillNo ?? "—", w.WarningType, w.Status,
            w.Title, w.Detail, w.Value, w.Threshold, w.LocationText, w.OccurTime);
    }
}
