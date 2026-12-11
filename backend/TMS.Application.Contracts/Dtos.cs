using TMS.Domain.Shared;

namespace TMS.Application.Contracts;

public record LoginInput(string UserName, string Password);
public record LoginOutput(string UserName, string DisplayName, string Role, Guid? CarrierId, Guid? VehicleId, string Token);

public record CreateOrderInput(
    string CustomerName, string GoodsName, decimal Weight, decimal Volume,
    string PickupAddress, DateTime PickupWindowStart, DateTime PickupWindowEnd,
    string DeliveryAddress, DateTime DeliveryWindowStart, DateTime DeliveryWindowEnd,
    string VehicleType, decimal ReferenceRate, string? IdempotencyKey = null, string? ExtRef = null);

public record ReviewInput(bool Approved, string? Reason = null, string? IdempotencyKey = null);
public record CancelInput(string Reason);
public record OrderQuery(string? Keyword, OrderStatus? Status, DateTime? From, DateTime? To, int Page = 1, int Size = 20);
public record BatchIds(List<Guid> Ids, bool Confirm = false);

public record DispatchInput(Guid CarrierId, Guid VehicleId, Guid? DriverId, DateTime PlannedArrivalTime, string? IdempotencyKey = null);
public record ReassignInput(Guid CarrierId, Guid VehicleId, Guid? DriverId, string Reason, string? IdempotencyKey = null);
public record AcceptInput(bool Accept, string? Reason = null, string? IdempotencyKey = null);

public record NodeInput(NodeType NodeType, DateTime OccurTime, decimal? Longitude, decimal? Latitude, string LocationText, string? Remark, string? IdempotencyKey = null, bool IsMakeup = false);
public record SignInput(string Signer, DateTime SignTime, string? Remark, string? IdempotencyKey = null);
public record PodInput(string FileName, string ContentType, long Size, string StoragePath, string? IdempotencyKey = null);
public record ExceptionInput(ExceptionType ExceptionType, string Description, decimal DelayHours, decimal? Longitude, decimal? Latitude, string LocationText, string? IdempotencyKey = null);
public record AssignInput(string Assignee, decimal ResponseHours, decimal CloseHours);
public record ResolveInput(string Measures, string Result);

public record FeeCalculateInput(Guid WaybillId, decimal Distance, decimal WaitingHours, decimal Weight, string? From, string? To, bool UseTiered = false);
public record FeeLineDto(FeeType FeeType, string RuleVersion, decimal Quantity, decimal UnitPrice, decimal Amount, bool TaxIncluded, string Description);
public record CalculateOutput(decimal Total, List<FeeLineDto> Lines);
public record StatementInput(Guid CarrierId, DateTime PeriodStart, DateTime PeriodEnd, string? IdempotencyKey = null);
public record DisputeInput(string Note);

public record CarrierInput(string Name, string LicenseNo, DateTime LicenseExpiry, DateTime ContractStart, DateTime ContractEnd, string AllowedVehicleTypes, decimal BasePrice);
public record VehicleInput(string PlateNo, string VehicleType, decimal MaxWeight, decimal MaxVolume, DateTime InspectionExpiry, DateTime InsuranceExpiry, Guid CarrierId);
public record DriverInput(string Name, string Phone, Guid CarrierId, Guid? VehicleId, Guid? UserId);
public record PricingRuleInput(string Name, FeeType FeeType, string ConfigJson, DateTime EffectiveFrom, DateTime? EffectiveTo, bool TaxIncluded);
public record DictInput(string Category, string Code, string Label, string? Extra, int Sort);
public record UserInput(string UserName, string DisplayName, string Password, UserRole Role, Guid? OrganizationId, Guid? CarrierId);

public record MapProxyOutput(bool Success, string? Message, string? Body, string Source = "tianditu");
/// <summary>P3 路径规划结果：Real=true 表示天地图真实驾车路径，false 表示稳定估算回退。</summary>
public record RouteResult(decimal DistanceKm, decimal DurationHours, bool Real, string Source);
public record TrackPointDto(DateTime Time, decimal Longitude, decimal Latitude, string Node);
public record DashboardDto(
    int TotalOrders, int PendingDispatch, int InTransit, int Exceptions,
    int PendingStatements, decimal MonthAmount, List<object> StatusDistribution, List<object> Alerts);

public record PagedResult<T>(List<T> Items, int Total, int Page, int Size);

// ---------- P1 REP 报表看板增强 (PRD V1.5) ----------
public record ReportQuery(DateTime? From, DateTime? To, Guid? OrganizationId, Guid? CarrierId);
public record OverviewDto(
    int OrderCount, int WaybillCount, decimal OnTimeRate, decimal ExceptionRate,
    decimal TotalAmount, List<object> Trend, string RangeLabel);
public record CarrierKpiDto(Guid CarrierId, string CarrierName, int WaybillCount, decimal OnTimeRate, decimal ExceptionRate, decimal AvgDurationHours);
public record FeeAnalysisDto(string Dimension, string Key, decimal Amount, decimal Percent);
public record CarrierKpiQuery(DateTime? From, DateTime? To, string? SortBy = "onTimeRate", bool Desc = true);

// ---------- P1 TRK 轨迹预警细化 (PRD V1.5) ----------
public record TrackReplayDto(Guid WaybillId, string WaybillNo, List<TrackPointDto> Points, int PointCount, bool HasCoordinate);
public record WarningQuery(WarningType? Type, WarningStatus? Status, Guid? WaybillId);
public record WarningDto(Guid Id, Guid WaybillId, string WaybillNo, WarningType WarningType, WarningStatus Status,
    string Title, string Detail, decimal Value, decimal Threshold, string LocationText, DateTime OccurTime);
public record ScanResultDto(int Created, int Skipped, int TotalWaybills);

// ---------- P1 INT 扩展接口对接层 (PRD V1.5) ----------
public record EndpointInput(string Name, IntegrationSystem System, IntegrationDirection Direction, string Endpoint,
    string Protocol, string Frequency, string Owner, bool IsEnabled = true, bool UseMock = true, bool MockFail = false, string? ConfigJson = null);
public record EndpointDto(Guid Id, string Name, IntegrationSystem System, IntegrationDirection Direction, string Endpoint,
    string Protocol, string Frequency, string Owner, bool IsEnabled, bool UseMock, bool MockFail);
public record IntegrationLogQuery(IntegrationSystem? System, IntegrationStatus? Status);
public record IntegrationLogDto(Guid Id, Guid EndpointId, IntegrationSystem System, IntegrationDirection Direction,
    string? ResponseBody, IntegrationStatus Status, long DurationMs, int RetryCount, string? ErrorMessage, DateTime ExecutedTime);
public record SyncResultDto(bool Success, string Message, int RetryCount, long DurationMs, Guid LogId,
    string? ResponseBody = null, string? ErrorMessage = null);

// ---------- P1 剩余项（一期增强补齐：DIS-04 / TRK-01 / TRK-02 / FIN-02 / RPT-05）----------
// DIS-04 多点配载
public record LoadPlanStop(string Name, decimal Longitude, decimal Latitude, decimal Weight, decimal Volume, DateTime? TimeWindowStart = null, DateTime? TimeWindowEnd = null);
public record LoadPlanInput(List<LoadPlanStop> Stops, Guid VehicleId);
public record LoadPlanDto(bool Valid, decimal TotalWeight, decimal TotalVolume, decimal MaxWeight, decimal MaxVolume,
    List<string> Violations, List<string> Conflicts, List<LoadPlanStop> OrderedStops, string Explanation);
// TRK-01 定位接入
public record TrackPointInput(decimal Longitude, decimal Latitude, decimal? Speed, DateTime OccurTime,
    string? LocationText, string? IdempotencyKey = null);
public record TrackPointDtoEx(Guid Id, decimal Longitude, decimal Latitude, decimal? Speed, DateTime OccurTime, string? LocationText, string Source);
// TRK-02 电子围栏
public record GeofenceInput(string Name, decimal CenterLng, decimal CenterLat, int RadiusMeters = 500, NodeType? TriggerNode = null);
public record GeofenceDto(Guid Id, Guid WaybillId, string Name, decimal CenterLng, decimal CenterLat, int RadiusMeters, NodeType? TriggerNode, bool IsActive);
public record GeofenceCheckInput(decimal Longitude, decimal Latitude, DateTime? OccurTime = null, string? IdempotencyKey = null);
public record GeofenceEventDto(Guid Id, Guid GeofenceId, string GeofenceName, GeofenceEvent Event, DateTime OccurTime, decimal Longitude, decimal Latitude);
// FIN-02 费用试算对比
public record EstimateInput(Guid? OrderId, Guid? WaybillId, string Stage, decimal Distance, decimal WaitingHours, decimal Weight);
public record EstimateDto(Guid Id, string Stage, decimal EstimatedAmount, decimal? FinalAmount, decimal? Difference, string? DifferenceReason);
public record EstimateCompareDto(EstimateDto Estimate, decimal FinalAmount, decimal Difference, string Reason);
// RPT-05 周期邮件订阅
public record SubscriptionInput(string Name, string ReportType, SubscriptionFrequency Frequency, string Recipients, Guid? CarrierId = null);
public record SubscriptionDto(Guid Id, string Name, string ReportType, SubscriptionFrequency Frequency, string Recipients,
    Guid? CarrierId, SubscriptionStatus Status, DateTime? NextSendTime, DateTime? LastSendTime, int SendCount);
public record SendResultDto(int DueCount, int SentCount, List<string> Messages, string Channel = "Mock");

// ---------- P2 二期（PRD V2.0 增补：M1 / M2 / M3 / M4）----------

// M1 CAR-05 / RPT-04 绩效
public record PerformanceQuery(DateTime? From, DateTime? To, Guid? CarrierId, string? SortBy = "score", bool Desc = true);
public record PerformanceDto(Guid CarrierId, string CarrierName, int WaybillCount, decimal OnTimeRate,
    decimal ExceptionRate, decimal PodTimelyRate, decimal Score, PerformanceGrade Grade,
    string Explanation, string RuleVersion);
public record PerformanceRuleDto(decimal WeightOnTime, decimal WeightException, decimal WeightPod,
    int GradeA, int GradeB, int GradeC, int PodTimelyHours, string RuleVersion);

// M2 POR-01~04 客户门户
public record PortalOrderDto(Guid Id, string OrderNo, string CustomerName, string GoodsName, string Route,
    OrderStatus Status, DateTime CreationTime, Guid? WaybillId);
public record PortalTrackDto(Guid WaybillId, string WaybillNo, List<TrackPointDto> Nodes, int Count);
public record PortalFeeDto(Guid WaybillId, string WaybillNo, decimal FeeTotal, string? StatementNo,
    string? StatementStatus, string Period);

// M3 SCH-01~02 智能调度
public record ScheduleSuggestInput(Guid OrderId, decimal? WeightCost = null, decimal? WeightTime = null, decimal? WeightReliability = null, string? IdempotencyKey = null);
public record CandidateDto(Guid CarrierId, string CarrierName, Guid VehicleId, string PlateNo,
    decimal Price, decimal CostScore, decimal TimeScore, decimal ReliabilityScore, decimal Score, string Reason);
public record SuggestionDto(Guid Id, string SuggestionNo, Guid OrderId, List<CandidateDto> Candidates,
    CandidateDto? Recommended, decimal WeightCost, decimal WeightTime, decimal WeightReliability,
    string Explanation, bool Adopted);

// M4 FIN-03~04 发票与总账
public record InvoiceInput(Guid StatementId, string? IdempotencyKey = null);
public record InvoiceDto(Guid Id, string InvoiceNo, Guid StatementId, Guid CarrierId, string CarrierName,
    decimal Amount, InvoiceStatus Status, DateTime? IssuedTime);
public record LedgerSyncDto(Guid Id, Guid InvoiceId, string InvoiceNo, LedgerSyncStatus Status,
    string? Response, long DurationMs, string? ErrorMessage, DateTime ExecutedTime);
