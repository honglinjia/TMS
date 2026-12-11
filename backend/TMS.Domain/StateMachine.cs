using TMS.Domain.Shared;

namespace TMS.Domain;

/// <summary>PRD 表 3-2 核心业务对象状态；非法流转直接拒绝，不写入数据。</summary>
public static class StateMachine
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Orders = new()
    {
        [OrderStatus.Draft] = [OrderStatus.PendingReview, OrderStatus.Cancelled],
        [OrderStatus.PendingReview] = [OrderStatus.Approved, OrderStatus.Draft, OrderStatus.Cancelled],
        [OrderStatus.Approved] = [OrderStatus.Closed, OrderStatus.Cancelled],
        [OrderStatus.Cancelled] = [],
        [OrderStatus.Closed] = []
    };

    private static readonly Dictionary<WaybillStatus, WaybillStatus[]> Waybills = new()
    {
        [WaybillStatus.PendingDispatch] = [WaybillStatus.Dispatched, WaybillStatus.Cancelled],
        [WaybillStatus.Dispatched] = [WaybillStatus.PickedUp, WaybillStatus.Exception, WaybillStatus.Cancelled],
        [WaybillStatus.PickedUp] = [WaybillStatus.InTransit, WaybillStatus.Exception],
        [WaybillStatus.InTransit] = [WaybillStatus.Signed, WaybillStatus.Exception],
        [WaybillStatus.Signed] = [WaybillStatus.PodReceived, WaybillStatus.Exception],
        [WaybillStatus.PodReceived] = [WaybillStatus.Settled],
        [WaybillStatus.Settled] = [],
        [WaybillStatus.Cancelled] = [],
        [WaybillStatus.Exception] = [WaybillStatus.InTransit, WaybillStatus.Cancelled, WaybillStatus.Settled]
    };

    private static readonly Dictionary<ExceptionStatus, ExceptionStatus[]> Tickets = new()
    {
        [ExceptionStatus.Pending] = [ExceptionStatus.Processing, ExceptionStatus.Escalated],
        [ExceptionStatus.Processing] = [ExceptionStatus.Closed, ExceptionStatus.Escalated],
        [ExceptionStatus.Escalated] = [ExceptionStatus.Processing, ExceptionStatus.Closed],
        [ExceptionStatus.Closed] = []
    };

    private static readonly Dictionary<StatementStatus, StatementStatus[]> Statements = new()
    {
        [StatementStatus.Draft] = [StatementStatus.PendingConfirm],
        [StatementStatus.PendingConfirm] = [StatementStatus.Disputed, StatementStatus.Confirmed],
        [StatementStatus.Disputed] = [StatementStatus.Confirmed],
        [StatementStatus.Confirmed] = [StatementStatus.Paid],
        [StatementStatus.Paid] = []
    };

    public static bool Can(OrderStatus from, OrderStatus to) => Orders[from].Contains(to);
    public static bool Can(WaybillStatus from, WaybillStatus to) => Waybills[from].Contains(to);
    public static bool Can(ExceptionStatus from, ExceptionStatus to) => Tickets[from].Contains(to);
    public static bool Can(StatementStatus from, StatementStatus to) => Statements[from].Contains(to);

    public static void EnsureOrder(OrderStatus from, OrderStatus to)
    {
        if (!Can(from, to))
            throw new TmsBusinessException("STATE_ORDER_001",
                $"订单当前状态为 {from}，不能变更为 {to}",
                "请检查订单状态后重试；如业务确需调整，请先走变更审批。");
    }

    public static void EnsureWaybill(WaybillStatus from, WaybillStatus to)
    {
        if (!Can(from, to))
            throw new TmsBusinessException("STATE_WAYBILL_001",
                $"运单当前状态为 {from}，不能变更为 {to}",
                "请先完成当前环节（异常需先关闭）再推进状态。");
    }

    public static void EnsureTicket(ExceptionStatus from, ExceptionStatus to)
    {
        if (!Can(from, to))
            throw new TmsBusinessException("STATE_EXCEPTION_001",
                $"异常工单当前状态为 {from}，不能变更为 {to}",
                "请刷新工单状态后再操作。");
    }

    public static void EnsureStatement(StatementStatus from, StatementStatus to)
    {
        if (!Can(from, to))
            throw new TmsBusinessException("STATE_STATEMENT_001",
                $"对账单当前状态为 {from}，不能变更为 {to}",
                "请按草稿→待确认→有差异/已确认→已付款顺序处理。");
    }

    /// <summary>PRD 表 4-20：异常分级与默认时限（业务确认前开发默认值）。</summary>
    public static (ExceptionLevel level, decimal responseHours, decimal closeHours, string escalateTo) ClassifyEx(ExceptionType type, decimal delayHours)
    {
        if (type is ExceptionType.CargoDamage or ExceptionType.Rejection or ExceptionType.VehicleFailure)
            return (ExceptionLevel.P3, 0.5m, 4, "业务负责人");
        if (delayHours > 2)
            return (ExceptionLevel.P2, 1, 12, "调度主管");
        return (ExceptionLevel.P1, 2, 24, "调度员");
    }
}

/// <summary>PRD 第四章（九）通用业务规则：精度、时间窗、附件。</summary>
public static class BizRules
{
    public static decimal Weight(decimal v) => Money.Round(v, 3);
    public static decimal Volume(decimal v) => Money.Round(v, 3);
    public static decimal Amount(decimal v) => Money.Round(v, 2);

    public static void CheckWindow(DateTime start, DateTime end)
    {
        if (end <= start)
            throw new TmsBusinessException("RULE_TIME_001", "时间窗结束时间必须晚于开始时间",
                "请调整提货/送达时间窗后重新提交。");
    }

    public static void CheckPositive(decimal value, string name)
    {
        if (value <= 0)
            throw new TmsBusinessException("RULE_NUMBER_001", $"{name}必须为正数",
                $"请填写有效的{name}。");
    }

    public static void CheckAttachment(string fileName, long size)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".pdf"))
            throw new TmsBusinessException("RULE_FILE_001", "仅支持 JPG、PNG、PDF 附件",
                "请转换格式后重新上传。");
        if (size > 10 * 1024 * 1024)
            throw new TmsBusinessException("RULE_FILE_002", "单个附件不能超过 10 MB",
                "请压缩文件后重新上传。");
    }
}

public static class Money
{
    public static decimal Round(decimal value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero);
}
