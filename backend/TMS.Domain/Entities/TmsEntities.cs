using TMS.Domain.Shared;

namespace TMS.Domain;

// ---------- Base ----------

public abstract class TmsEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreationTime { get; set; } = DateTime.Now;
    public string? Creator { get; set; }
    public DateTime? LastModificationTime { get; set; }
    public string? LastModifier { get; set; }
}

// ---------- Master data ----------

public class Organization : TmsEntity
{
    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }
    public string Code { get; set; } = "";
}

public class AppUser : TmsEntity
{
    public string UserName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public UserRole Role { get; set; }
    public Guid? OrganizationId { get; set; }
    public Guid? CarrierId { get; set; }
    public Guid? VehicleId { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Carrier : TmsEntity
{
    public string Name { get; set; } = "";
    public string LicenseNo { get; set; } = "";
    public DateTime LicenseExpiry { get; set; }
    public CarrierStatus Status { get; set; } = CarrierStatus.Pending;
    public DateTime ContractStart { get; set; }
    public DateTime ContractEnd { get; set; }
    public string AllowedVehicleTypes { get; set; } = "";
    public decimal OnTimeRate { get; set; }
    public decimal BasePrice { get; set; }
}

public class Vehicle : TmsEntity
{
    public string PlateNo { get; set; } = "";
    public string VehicleType { get; set; } = "厢式货车";
    public decimal MaxWeight { get; set; }
    public decimal MaxVolume { get; set; }
    public DateTime InspectionExpiry { get; set; }
    public DateTime InsuranceExpiry { get; set; }
    public Guid CarrierId { get; set; }
    public bool IsAvailable { get; set; } = true;
}

public class Driver : TmsEntity
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public Guid CarrierId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? UserId { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PricingRule : TmsEntity
{
    public string Name { get; set; } = "";
    public FeeType FeeType { get; set; }
    public string ConfigJson { get; set; } = "{}";
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public int Version { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public bool TaxIncluded { get; set; } = true;
}

public class SysDictionary : TmsEntity
{
    public string Category { get; set; } = "";
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Extra { get; set; }
    public int Sort { get; set; }
}

// ---------- Business ----------

public class TransportOrder : TmsEntity
{
    public string OrderNo { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public Guid? CustomerId { get; set; }
    public string GoodsName { get; set; } = "";
    public decimal Weight { get; set; }
    public decimal Volume { get; set; }
    public string PickupAddress { get; set; } = "";
    public DateTime PickupWindowStart { get; set; }
    public DateTime PickupWindowEnd { get; set; }
    public string DeliveryAddress { get; set; } = "";
    public DateTime DeliveryWindowStart { get; set; }
    public DateTime DeliveryWindowEnd { get; set; }
    public string VehicleType { get; set; } = "厢式货车";
    public decimal ReferenceRate { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Draft;
    public string? IdempotencyKey { get; set; }
    public string? Fingerprint { get; set; }
    public string? Reviewer { get; set; }
    public DateTime? ReviewTime { get; set; }
    public string? RejectReason { get; set; }
    public string? ChangeReason { get; set; }
    public Guid? ParentOrderId { get; set; }
    public string? ExtRef { get; set; }
    public decimal EstimatedFee { get; set; }
}

public class Waybill : TmsEntity
{
    public string WaybillNo { get; set; } = "";
    public Guid OrderId { get; set; }
    public Guid CarrierId { get; set; }
    public Guid VehicleId { get; set; }
    public Guid? DriverId { get; set; }
    public string Route { get; set; } = "";
    public WaybillStatus Status { get; set; } = WaybillStatus.PendingDispatch;
    public DateTime PlannedArrivalTime { get; set; }
    public DateTime? AcceptedTime { get; set; }
    public DateTime? PickedUpTime { get; set; }
    public DateTime? SignedTime { get; set; }
    public DateTime? PodTime { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? RejectReason { get; set; }
    public string? ReassignReason { get; set; }
    public Guid? OriginalCarrierId { get; set; }
    public decimal ActualDistance { get; set; }
    public decimal WaitingHours { get; set; }
    public decimal TotalFee { get; set; }
}

public class WaybillNode : TmsEntity
{
    public Guid WaybillId { get; set; }
    public NodeType NodeType { get; set; }
    public string NodeName { get; set; } = "";
    public DateTime OccurTime { get; set; }
    public decimal? Longitude { get; set; }
    public decimal? Latitude { get; set; }
    public string LocationText { get; set; } = "";
    public string? Operator { get; set; }
    public string? Remark { get; set; }
    public string? IdempotencyKey { get; set; }
    public bool IsMakeup { get; set; }
}

public class Attachment : TmsEntity
{
    public Guid? WaybillId { get; set; }
    public Guid? ExceptionId { get; set; }
    public AttachmentKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public string StoragePath { get; set; } = "";
    public string Uploader { get; set; } = "";
}

public class ExceptionTicket : TmsEntity
{
    public string TicketNo { get; set; } = "";
    public Guid WaybillId { get; set; }
    public ExceptionType ExceptionType { get; set; }
    public ExceptionLevel Level { get; set; }
    public string Description { get; set; } = "";
    public decimal? Longitude { get; set; }
    public decimal? Latitude { get; set; }
    public string LocationText { get; set; } = "";
    public ExceptionStatus Status { get; set; } = ExceptionStatus.Pending;
    public string? Assignee { get; set; }
    public DateTime? AssignedTime { get; set; }
    public DateTime? ResponseDeadline { get; set; }
    public DateTime? CloseDeadline { get; set; }
    public string? Measures { get; set; }
    public string? Result { get; set; }
    public DateTime? CloseTime { get; set; }
    public int EscalationCount { get; set; }
    public string? IdempotencyKey { get; set; }
}

public class FeeDetail : TmsEntity
{
    public Guid WaybillId { get; set; }
    public Guid? StatementId { get; set; }
    public FeeType FeeType { get; set; }
    public string RuleVersion { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public bool TaxIncluded { get; set; } = true;
    public string Description { get; set; } = "";
    public bool IsEstimated { get; set; }
}

public class ReconciliationStatement : TmsEntity
{
    public string StatementNo { get; set; } = "";
    public Guid CarrierId { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public StatementStatus Status { get; set; } = StatementStatus.Draft;
    public decimal TotalAmount { get; set; }
    public string? DisputeNote { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTime? ConfirmedTime { get; set; }
    public DateTime? PaidTime { get; set; }
}

public class OperationLog : TmsEntity
{
    public string ObjectType { get; set; } = "";
    public string ObjectId { get; set; } = "";
    public string Action { get; set; } = "";
    public string? Operator { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;
    public string? BeforeValue { get; set; }
    public string? AfterValue { get; set; }
    public string Source { get; set; } = "web";
    public string? ErrorCode { get; set; }
}

public class IdempotencyRecord : TmsEntity
{
    public string Key { get; set; } = "";
    public string Scope { get; set; } = "";
    public string ResponseJson { get; set; } = "{}";
}

public class Notification : TmsEntity
{
    public string Type { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public bool IsRead { get; set; }
    public Guid? RelatedId { get; set; }
}

public class TimetablePreset : TmsEntity
{
    public string Name { get; set; } = "";
    public string ConfigJson { get; set; } = "{}";
}

// ---------- P1: TRK 轨迹预警 (PRD V1.5) ----------

public class WarningRecord : TmsEntity
{
    public Guid WaybillId { get; set; }
    public WarningType WarningType { get; set; }
    public WarningStatus Status { get; set; } = WarningStatus.Open;
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public decimal Value { get; set; }
    public decimal Threshold { get; set; }
    public decimal? Longitude { get; set; }
    public decimal? Latitude { get; set; }
    public string LocationText { get; set; } = "";
    public string? Fingerprint { get; set; }
    public DateTime OccurTime { get; set; }
    public DateTime? AcknowledgedTime { get; set; }
    public DateTime? ResolvedTime { get; set; }
    public string? Handler { get; set; }
    public string? Note { get; set; }
}

// ---------- P1: INT 扩展接口对接层 (PRD V1.5) ----------

public class IntegrationEndpoint : TmsEntity
{
    public string Name { get; set; } = "";
    public IntegrationSystem System { get; set; }
    public IntegrationDirection Direction { get; set; }
    public string Endpoint { get; set; } = "";
    public string Protocol { get; set; } = "HTTPS/JSON";
    public string Frequency { get; set; } = "";
    public string Owner { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public bool UseMock { get; set; } = true;
    public bool MockFail { get; set; } = false;
    public string? ConfigJson { get; set; }
}

public class IntegrationLog : TmsEntity
{
    public Guid EndpointId { get; set; }
    public IntegrationSystem System { get; set; }
    public IntegrationDirection Direction { get; set; }
    public string? RequestBody { get; set; }
    public string? ResponseBody { get; set; }
    public IntegrationStatus Status { get; set; }
    public long DurationMs { get; set; }
    public int RetryCount { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime ExecutedTime { get; set; } = DateTime.Now;
}

// ---------- P1 剩余项（一期增强补齐）----------

/// <summary>TRK-01 定位接入：在途按 30 秒/点上报并存储轨迹。</summary>
public class TrackPoint : TmsEntity
{
    public Guid WaybillId { get; set; }
    public decimal Longitude { get; set; }
    public decimal Latitude { get; set; }
    public decimal? Speed { get; set; }
    public DateTime OccurTime { get; set; }
    public string? LocationText { get; set; }
    public string Source { get; set; } = "driver-h5";
    public string? IdempotencyKey { get; set; }
}

/// <summary>TRK-02 电子围栏：按提送点设围栏，进入/离开触发节点提醒与偏航预警。</summary>
public class Geofence : TmsEntity
{
    public Guid WaybillId { get; set; }
    public string Name { get; set; } = "";
    public decimal CenterLng { get; set; }
    public decimal CenterLat { get; set; }
    public int RadiusMeters { get; set; } = 500;
    public NodeType? TriggerNode { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>TRK-02 围栏事件记录（进入/离开，供回放与预警）。</summary>
public class GeofenceEventRecord : TmsEntity
{
    public Guid GeofenceId { get; set; }
    public Guid WaybillId { get; set; }
    public GeofenceEvent Event { get; set; }
    public DateTime OccurTime { get; set; }
    public decimal Longitude { get; set; }
    public decimal Latitude { get; set; }
    public string? IdempotencyKey { get; set; }
}

/// <summary>FIN-02 费用试算快照：订单/运单阶段试算，与最终计费差异对比。</summary>
public class FeeEstimate : TmsEntity
{
    public Guid? OrderId { get; set; }
    public Guid? WaybillId { get; set; }
    public string Stage { get; set; } = "order";
    public decimal Distance { get; set; }
    public decimal WaitingHours { get; set; }
    public decimal Weight { get; set; }
    public decimal EstimatedAmount { get; set; }
    public decimal? FinalAmount { get; set; }
    public decimal? Difference { get; set; }
    public string? DifferenceReason { get; set; }
    public string RuleVersion { get; set; } = "v1";
}

/// <summary>RPT-05 周期性邮件订阅：按频率发送报表。</summary>
public class ReportSubscription : TmsEntity
{
    public string Name { get; set; } = "";
    public string ReportType { get; set; } = "overview";
    public SubscriptionFrequency Frequency { get; set; } = SubscriptionFrequency.Weekly;
    public string Recipients { get; set; } = "";
    public Guid? CarrierId { get; set; }
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
    public DateTime? NextSendTime { get; set; }
    public DateTime? LastSendTime { get; set; }
    public int SendCount { get; set; }
}

// ---------- P2 二期（PRD V2.0 增补：M1 绩效 / M3 调度 / M4 财务集成）----------

/// <summary>CAR-05 承运商绩效评分快照（唯一键：承运商 + 统计区间 + 规则版本）。</summary>
public class CarrierPerformance : TmsEntity
{
    public Guid CarrierId { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public int WaybillCount { get; set; }
    public decimal OnTimeRate { get; set; }
    public decimal ExceptionRate { get; set; }
    public decimal PodTimelyRate { get; set; }
    public decimal Score { get; set; }
    public PerformanceGrade Grade { get; set; }
    public string Explanation { get; set; } = "";
    public string RuleVersion { get; set; } = "v2.0";
}

/// <summary>SCH-01 多目标派车建议（不自动派车，人工确认后走 DIS-03）。</summary>
public class DispatchSuggestion : TmsEntity
{
    public Guid OrderId { get; set; }
    public string SuggestionNo { get; set; } = "";
    public string CandidatesJson { get; set; } = "[]";
    public Guid? RecommendedCarrierId { get; set; }
    public Guid? RecommendedVehicleId { get; set; }
    public decimal WeightCost { get; set; }
    public decimal WeightTime { get; set; }
    public decimal WeightReliability { get; set; }
    public string Explanation { get; set; } = "";
    public bool Adopted { get; set; }
    public string? IdempotencyKey { get; set; }
}

/// <summary>FIN-03 发票：由已确认/已付款对账单生成，同一账单仅一张有效发票。</summary>
public class Invoice : TmsEntity
{
    public string InvoiceNo { get; set; } = "";
    public Guid StatementId { get; set; }
    public Guid CarrierId { get; set; }
    public decimal Amount { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public DateTime? IssuedTime { get; set; }
    public string? IdempotencyKey { get; set; }
}

/// <summary>FIN-04 总账同步日志：Mock 适配器回执、幂等与重试。</summary>
public class LedgerSyncLog : TmsEntity
{
    public Guid InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string Target { get; set; } = "finance-ledger";
    public LedgerSyncStatus Status { get; set; }
    public string? Response { get; set; }
    public long DurationMs { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime ExecutedTime { get; set; } = DateTime.Now;
}
