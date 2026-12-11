using Microsoft.AspNetCore.Http;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>PRD 表 4-3 / 4-4：EXE-01~05、TRK-03/04</summary>
public class ExecutionService : TmsServiceBase
{
    private static readonly NodeType[] NodeOrder = [NodeType.Pickup, NodeType.Departure, NodeType.Transit, NodeType.Arrival, NodeType.Signed];

    public ExecutionService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    private async Task<Waybill> GetWaybillAsync(Guid id) =>
        await db.Waybills.FindAsync(id) ?? throw new TmsBusinessException("EXE_404", "运单不存在", "请刷新后重试。");

    private async Task CheckNodeOrderAsync(Guid waybillId, NodeType type, DateTime occurTime, string? idempotencyKey)
    {
        if (!string.IsNullOrWhiteSpace(idempotencyKey) &&
            await db.Nodes.AnyAsync(n => n.IdempotencyKey == idempotencyKey))
            throw new TmsBusinessException("EXE_NODE_DUP", "该节点已上报", "请勿重复提交。");
        var last = await db.Nodes.Where(n => n.WaybillId == waybillId).OrderByDescending(n => n.OccurTime).FirstOrDefaultAsync();
        if (last is null) return;
        if (Array.IndexOf(NodeOrder, type) < Array.IndexOf(NodeOrder, last.NodeType))
            throw new TmsBusinessException("EXE_NODE_ORDER", $"节点顺序错误：不能在上一个节点 {last.NodeName} 之前上报 {type}", "请按顺序上报节点。");
        if (occurTime < last.OccurTime)
            throw new TmsBusinessException("EXE_NODE_TIME", "节点时间不得早于上一节点时间", "请填写正确的时间后重试。");
    }

    private async Task AddNodeAsync(Waybill wb, NodeInput input)
    {
        db.Nodes.Add(new WaybillNode
        {
            WaybillId = wb.Id, NodeType = input.NodeType, NodeName = input.NodeType.ToString(),
            OccurTime = input.OccurTime, Longitude = input.Longitude, Latitude = input.Latitude,
            LocationText = input.LocationText, Remark = input.Remark, Operator = UserName,
            IdempotencyKey = input.IdempotencyKey, IsMakeup = input.IsMakeup
        });
        await db.SaveChangesAsync();
        await LogAsync("WaybillNode", wb.Id.ToString(), "NodeReported", null,
            new { input.NodeType, input.OccurTime, input.LocationText, input.IsMakeup });
    }

    /// <summary>EXE-01 提货签到（时间与位置必填，上传装货凭证）。</summary>
    public async Task<Waybill> PickupAsync(Guid waybillId, NodeInput input, string? fileName = null, long fileSize = 0)
    {
        var wb = await GetWaybillAsync(waybillId);
        StateMachine.EnsureWaybill(wb.Status, WaybillStatus.PickedUp);
        await CheckNodeOrderAsync(waybillId, NodeType.Pickup, input.OccurTime, input.IdempotencyKey);
        if (string.IsNullOrWhiteSpace(input.LocationText))
            throw new TmsBusinessException("EXE_LOC_001", "签到位置为必填项", "请开启定位或手动填写位置后签到。");
        if (fileName is not null) BizRules.CheckAttachment(fileName, fileSize);
        var before = new { wb.Status };
        wb.Status = WaybillStatus.PickedUp;
        wb.PickedUpTime = input.OccurTime;
        await AddNodeAsync(wb, input with { NodeType = NodeType.Pickup });
        await db.SaveChangesAsync();
        await LogAsync("Waybill", waybillId.ToString(), "Pickup", before, new { wb.Status, wb.PickedUpTime });
        return wb;
    }

    /// <summary>EXE-02 在途节点上报（支持离线缓存补传，补传不产生重复记录）。</summary>
    public async Task<Waybill> ReportNodeAsync(Guid waybillId, NodeInput input)
    {
        var wb = await GetWaybillAsync(waybillId);
        await CheckNodeOrderAsync(waybillId, input.NodeType, input.OccurTime, input.IdempotencyKey);
        var before = new { wb.Status };
        switch (input.NodeType)
        {
            case NodeType.Departure:
                StateMachine.EnsureWaybill(wb.Status, WaybillStatus.InTransit);
                wb.Status = WaybillStatus.InTransit; break;
            case NodeType.Signed:
                StateMachine.EnsureWaybill(wb.Status, WaybillStatus.Signed);
                wb.Status = WaybillStatus.Signed; wb.SignedTime = input.OccurTime; break;
        }
        await AddNodeAsync(wb, input);
        await db.SaveChangesAsync();
        await LogAsync("Waybill", waybillId.ToString(), "Node", before, new { wb.Status, input.NodeType });
        return wb;
    }

    /// <summary>EXE-03 签收与回单：签收进入已签收，上传回单后进入已回单。</summary>
    public async Task<Waybill> SignAsync(Guid waybillId, SignInput input)
    {
        var wb = await GetWaybillAsync(waybillId);
        StateMachine.EnsureWaybill(wb.Status, WaybillStatus.Signed);
        if (string.IsNullOrWhiteSpace(input.Signer))
            throw new TmsBusinessException("EXE_SIGN_001", "签收人为必填项", "请填写签收人姓名。");
        var before = new { wb.Status };
        wb.Status = WaybillStatus.Signed;
        wb.SignedTime = input.SignTime;
        await db.SaveChangesAsync();
        await LogAsync("Waybill", waybillId.ToString(), "Sign", before, new { wb.Status, input.Signer, input.SignTime });
        await NotifyAsync("Signed", "customer", "运单已签收", $"运单 {wb.WaybillNo} 已签收，请确认回单。", wb.Id);
        return wb;
    }

    public async Task<Waybill> UploadPodAsync(Guid waybillId, PodInput input)
    {
        var wb = await GetWaybillAsync(waybillId);
        StateMachine.EnsureWaybill(wb.Status, WaybillStatus.PodReceived);
        BizRules.CheckAttachment(input.FileName, input.Size);
        var count = await db.Attachments.CountAsync(a => a.WaybillId == waybillId);
        if (count >= 10)
            throw new TmsBusinessException("EXE_FILE_001", "单运单附件不能超过 10 个", "请删除多余附件后再上传。");
        db.Attachments.Add(new Attachment
        {
            WaybillId = waybillId, Kind = AttachmentKind.PodPhoto, FileName = input.FileName,
            ContentType = input.ContentType, Size = input.Size, StoragePath = input.StoragePath, Uploader = UserName
        });
        var before = new { wb.Status };
        wb.Status = WaybillStatus.PodReceived;
        wb.PodTime = DateTime.Now;
        await db.SaveChangesAsync();
        await LogAsync("Waybill", waybillId.ToString(), "Pod", before, new { wb.Status, input.FileName });
        return wb;
    }

    /// <summary>EXE-04 异常上报：自动生成工单、分级并指派责任人。</summary>
    public Task<ExceptionTicket> ReportExceptionAsync(Guid waybillId, ExceptionInput input) =>
        IdempotentAsync("exception.report", input.IdempotencyKey, async () =>
        {
            var wb = await GetWaybillAsync(waybillId);
            if (string.IsNullOrWhiteSpace(input.Description))
                throw new TmsBusinessException("EXE_EX_001", "异常描述为必填项", "请描述发生了什么。");
            var (level, responseHours, closeHours, escalateTo) = StateMachine.ClassifyEx(input.ExceptionType, input.DelayHours);
            var ticket = new ExceptionTicket
            {
                TicketNo = NextNo("EX", Guid.NewGuid()), WaybillId = waybillId,
                ExceptionType = input.ExceptionType, Level = level, Description = input.Description,
                Longitude = input.Longitude, Latitude = input.Latitude, LocationText = input.LocationText,
                Status = ExceptionStatus.Pending, Assignee = escalateTo, AssignedTime = DateTime.Now,
                ResponseDeadline = DateTime.Now.AddHours((double)responseHours),
                CloseDeadline = DateTime.Now.AddHours((double)closeHours),
                IdempotencyKey = input.IdempotencyKey, Creator = UserName
            };
            db.Exceptions.Add(ticket);
            StateMachine.EnsureWaybill(wb.Status, WaybillStatus.Exception);
            wb.Status = WaybillStatus.Exception;
            await db.SaveChangesAsync();
            await LogAsync("Exception", ticket.Id.ToString(), "Report", null, new { ticket.TicketNo, ticket.Level, ticket.Assignee });
            await NotifyAsync("Exception", escalateTo, $"{level} 异常上报", $"运单 {wb.WaybillNo} 上报 {input.ExceptionType}，请及时响应。", ticket.Id);
            if (level == ExceptionLevel.P3)
                await NotifyAsync("ExceptionUrgent", "admin", "严重异常", $"运单 {wb.WaybillNo} 发生 {input.ExceptionType}，请立即处理。", ticket.Id);
            return ticket;
        });

    /// <summary>EXE-05 异常闭环：指派、处理、关闭；关闭后回写运单状态。</summary>
    public async Task<ExceptionTicket> AssignAsync(Guid ticketId, AssignInput input)
    {
        var t = await db.Exceptions.FindAsync(ticketId) ?? throw new TmsBusinessException("EXE_EX_404", "异常工单不存在", "请刷新后重试。");
        StateMachine.EnsureTicket(t.Status, ExceptionStatus.Processing);
        var before = new { t.Status, t.Assignee };
        t.Status = ExceptionStatus.Processing;
        t.Assignee = input.Assignee;
        t.AssignedTime = DateTime.Now;
        t.ResponseDeadline = DateTime.Now.AddHours((double)input.ResponseHours);
        t.CloseDeadline = DateTime.Now.AddHours((double)input.CloseHours);
        await db.SaveChangesAsync();
        await LogAsync("Exception", ticketId.ToString(), "Assign", before, new { t.Status, t.Assignee });
        await NotifyAsync("Assigned", input.Assignee, "异常工单指派", $"工单 {t.TicketNo} 已指派给您。", t.Id);
        return t;
    }

    public async Task<ExceptionTicket> CloseAsync(Guid ticketId, ResolveInput input)
    {
        var t = await db.Exceptions.FindAsync(ticketId) ?? throw new TmsBusinessException("EXE_EX_404", "异常工单不存在", "请刷新后重试。");
        if (string.IsNullOrWhiteSpace(input.Measures))
            throw new TmsBusinessException("EXE_CLOSE_001", "关闭前必须填写处理措施", "请补充处理措施与结果。");
        StateMachine.EnsureTicket(t.Status, ExceptionStatus.Closed);
        var before = new { t.Status };
        t.Status = ExceptionStatus.Closed;
        t.Measures = input.Measures; t.Result = input.Result; t.CloseTime = DateTime.Now;
        var wb = await db.Waybills.FindAsync(t.WaybillId);
        if (wb is not null && wb.Status == WaybillStatus.Exception)
        {
            wb.Status = WaybillStatus.InTransit;
            await LogAsync("Waybill", wb.Id.ToString(), "ResumeFromException", new { Status = WaybillStatus.Exception }, new { wb.Status });
        }
        await db.SaveChangesAsync();
        await LogAsync("Exception", ticketId.ToString(), "Close", before, new { t.Status, t.CloseTime });
        return t;
    }

    public async Task<int> EscalateTimeoutsAsync()
    {
        var now = DateTime.Now;
        var list = await db.Exceptions.Where(e => e.Status != ExceptionStatus.Closed && e.Status != ExceptionStatus.Escalated && e.ResponseDeadline < now).ToListAsync();
        foreach (var t in list)
        {
            StateMachine.EnsureTicket(t.Status, ExceptionStatus.Escalated);
            var before = new { t.Status, t.Assignee };
            t.Status = ExceptionStatus.Escalated;
            t.EscalationCount++;
            t.Assignee = t.Level == ExceptionLevel.P3 ? "业务负责人" : "调度主管";
            await LogAsync("Exception", t.Id.ToString(), "TimeoutEscalate", before, new { t.Status, t.Assignee });
            await NotifyAsync("Escalated", t.Assignee, "异常超时升级", $"工单 {t.TicketNo} 已超时，请立即处理。", t.Id);
        }
        await db.SaveChangesAsync();
        return list.Count;
    }

    /// <summary>TRK-03 运输看板 + TRK-04 时效预警。</summary>
    public async Task<DashboardDto> DashboardAsync()
    {
        var totalOrders = await db.Orders.CountAsync();
        var pending = await db.Orders.CountAsync(o => o.Status == OrderStatus.Approved && !db.Waybills.Any(w => w.OrderId == o.Id && w.Status != WaybillStatus.Cancelled));
        var inTransit = await db.Waybills.CountAsync(w => w.Status == WaybillStatus.PickedUp || w.Status == WaybillStatus.InTransit);
        var exceptions = await db.Exceptions.CountAsync(e => e.Status != ExceptionStatus.Closed);
        var pendingStatements = await db.Statements.CountAsync(s => s.Status == StatementStatus.PendingConfirm || s.Status == StatementStatus.Disputed);
        var monthAmount = await db.FeeDetails.Where(f => f.CreationTime >= DateTime.Now.AddMonths(-1)).SumAsync(f => f.Amount);
        var distribution = await db.Waybills.GroupBy(w => w.Status).Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync();
        var alerts = await db.Waybills.Where(w => w.Status == WaybillStatus.InTransit && w.PlannedArrivalTime < DateTime.Now.AddHours(4))
            .Select(w => new { w.WaybillNo, w.PlannedArrivalTime, level = w.PlannedArrivalTime < DateTime.Now ? "red" : "yellow" }).ToListAsync();
        return new DashboardDto(totalOrders, pending, inTransit, exceptions, pendingStatements,
            BizRules.Amount(monthAmount), distribution.Cast<object>().ToList(), alerts.Cast<object>().ToList());
    }

    public async Task<int> CheckArrivalWarningsAsync()
    {
        var now = DateTime.Now;
        var list = await db.Waybills.Where(w => (w.Status == WaybillStatus.InTransit || w.Status == WaybillStatus.PickedUp)
            && w.PlannedArrivalTime < now.AddHours(4)).ToListAsync();
        foreach (var w in list)
            await NotifyAsync("ArrivalWarning", "dispatcher", "时效预警", $"运单 {w.WaybillNo} 计划到达时间 {w.PlannedArrivalTime:HH:mm}，请关注。", w.Id);
        return list.Count;
    }

    public async Task<List<object>> TrackAsync(Guid waybillId)
    {
        var q = await ScopedWaybillsAsync();
        if (!await q.AnyAsync(w => w.Id == waybillId))
            throw new TmsBusinessException("AUTH_014", "无权查看该运单", "请确认运单是否属于您的权限范围。");
        return await db.Nodes.Where(n => n.WaybillId == waybillId).OrderBy(n => n.OccurTime)
            .Select(n => new { n.OccurTime, n.Longitude, n.Latitude, n.NodeName, n.LocationText })
            .Cast<object>().ToListAsync();
    }
}
