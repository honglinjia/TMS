using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TMS.Application;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;

namespace TMS.HttpApi.Controllers;

[ApiController]
[Route("api/[controller]/[action]")]
public abstract class TmsControllerBase : ControllerBase
{
    protected string IdempotencyKey => Request.Headers["Idempotency-Key"].FirstOrDefault() ?? "";
}

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService service;
    public AuthController(AuthService service) => this.service = service;

    [HttpPost("login")]
    public Task<LoginOutput> Login([FromBody] LoginInput input) => service.LoginAsync(input);

    [HttpGet("health")]
    public object Health() => new { ok = true, service = "TMS.Api", time = DateTime.Now };
}

[ApiController]
[Route("api/orders")]
public class OrdersController : TmsControllerBase
{
    private readonly OrderService service;
    public OrdersController(OrderService service) => this.service = service;

    [HttpGet] public Task<PagedResult<TransportOrder>> List([FromQuery] OrderQuery q) => service.QueryAsync(q);
    [HttpPost] public Task<TransportOrder> Create([FromBody] CreateOrderInput input) => service.CreateAsync(input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("{id}/submit")] public Task<TransportOrder> Submit(Guid id) => service.SubmitAsync(id, IdempotencyKey);
    [HttpPost("{id}/review")] public Task<TransportOrder> Review(Guid id, [FromBody] ReviewInput input) => service.ReviewAsync(id, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("{id}/cancel")] public Task<TransportOrder> Cancel(Guid id, [FromBody] CancelInput input) => service.CancelAsync(id, input);
    [HttpPost("batch-review")] public Task<int> BatchReview([FromBody] BatchIds input) => service.BatchReviewAsync(input);
    [HttpGet("export")] public Task<object> Export([FromQuery] OrderQuery q) => service.ExportAsync(q);
}

[ApiController]
[Route("api/dispatch")]
public class DispatchController : TmsControllerBase
{
    private readonly DispatchService service;
    public DispatchController(DispatchService service) => this.service = service;

    [HttpGet("pool")] public Task<PagedResult<object>> Pool([FromQuery] string? keyword, [FromQuery] string? vehicleType, [FromQuery] int page = 1, [FromQuery] int size = 20)
        => service.PoolAsync(keyword, vehicleType, page, size);
    [HttpGet("recommend/{orderId}")] public Task<List<object>> Recommend(Guid orderId, [FromQuery] string strategy = "cost") => service.RecommendAsync(orderId, strategy);
    [HttpPost("{orderId}")] public Task<Waybill> Dispatch(Guid orderId, [FromBody] DispatchInput input) => service.DispatchAsync(orderId, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("{id}/reassign")] public Task<Waybill> Reassign(Guid id, [FromBody] ReassignInput input) => service.ReassignAsync(id, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("{id}/accept")] public Task<Waybill> Accept(Guid id, [FromBody] AcceptInput input) => service.AcceptAsync(id, input);
    [HttpGet("tasks")] public Task<List<object>> Tasks() => service.MyTasksAsync();
}

[ApiController]
[Route("api/execution")]
public class ExecutionController : TmsControllerBase
{
    private readonly ExecutionService service;
    private readonly MasterDataService master;
    public ExecutionController(ExecutionService service, MasterDataService master) { this.service = service; this.master = master; }

    [HttpPost("{id}/pickup")] public Task<Waybill> Pickup(Guid id, [FromBody] NodeInput input) => service.PickupAsync(id, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("{id}/node")] public Task<Waybill> Node(Guid id, [FromBody] NodeInput input) => service.ReportNodeAsync(id, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("{id}/sign")] public Task<Waybill> Sign(Guid id, [FromBody] SignInput input) => service.SignAsync(id, input);
    [HttpPost("{id}/pod")] public Task<Waybill> Pod(Guid id, [FromBody] PodInput input) => service.UploadPodAsync(id, input);
    [HttpPost("{id}/exception")] public Task<ExceptionTicket> Exception(Guid id, [FromBody] ExceptionInput input) => service.ReportExceptionAsync(id, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet("exceptions")] public Task<List<object>> Exceptions([FromQuery] ExceptionStatus? status) => master.ExceptionsAsync(status);
    [HttpPost("exceptions/{id}/assign")] public Task<ExceptionTicket> Assign(Guid id, [FromBody] AssignInput input) => service.AssignAsync(id, input);
    [HttpPost("exceptions/{id}/close")] public Task<ExceptionTicket> Close(Guid id, [FromBody] ResolveInput input) => service.CloseAsync(id, input);
    [HttpPost("exceptions/escalate")] public Task<int> Escalate() => service.EscalateTimeoutsAsync();
    [HttpGet("dashboard")] public Task<DashboardDto> Dashboard() => service.DashboardAsync();
    [HttpPost("warnings")] public Task<int> Warnings() => service.CheckArrivalWarningsAsync();
    [HttpGet("track/{id}")] public Task<List<object>> Track(Guid id) => service.TrackAsync(id);
}

[ApiController]
[Route("api/finance")]
public class FinanceController : TmsControllerBase
{
    private readonly FinanceService service;
    private readonly MasterDataService master;
    public FinanceController(FinanceService service, MasterDataService master) { this.service = service; this.master = master; }

    [HttpPost("calculate")] public Task<CalculateOutput> Calculate([FromBody] FeeCalculateInput input) => service.CalculateAsync(input);
    [HttpPost("settle")] public Task<CalculateOutput> Settle([FromBody] FeeCalculateInput input) => service.SettleAsync(input.WaybillId, input);
    [HttpPost("statements")] public Task<ReconciliationStatement> Generate([FromBody] StatementInput input) => service.GenerateStatementAsync(input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet("statements")] public Task<List<object>> Statements() => master.StatementsAsync();
    [HttpGet("statements/{id}")] public Task<object> Detail(Guid id) => service.StatementDetailAsync(id);
    [HttpPost("statements/{id}/submit")] public Task<ReconciliationStatement> Submit(Guid id) => service.SubmitAsync(id);
    [HttpPost("statements/{id}/confirm")] public Task<ReconciliationStatement> Confirm(Guid id) => service.ConfirmAsync(id, IdempotencyKey);
    [HttpPost("statements/{id}/dispute")] public Task<ReconciliationStatement> Dispute(Guid id, [FromBody] DisputeInput input) => service.DisputeAsync(id, input);
    [HttpPost("statements/{id}/resolve")] public Task<ReconciliationStatement> Resolve(Guid id, [FromBody] DisputeInput input) => service.ResolveDisputeAsync(id, input);
    [HttpPost("statements/{id}/paid")] public Task<ReconciliationStatement> Paid(Guid id) => service.MarkPaidAsync(id, IdempotencyKey);
}

[ApiController]
[Route("api/master")]
public class MasterController : TmsControllerBase
{
    private readonly MasterDataService service;
    public MasterController(MasterDataService service) => this.service = service;

    [HttpPost("carriers")] public Task<Carrier> CreateCarrier([FromBody] CarrierInput input) => service.CreateCarrierAsync(input);
    [HttpPost("carriers/{id}/status")] public Task<Carrier> CarrierStatus(Guid id, [FromQuery] CarrierStatus status) => service.SetCarrierStatusAsync(id, status);
    [HttpPost("vehicles")] public Task<Vehicle> CreateVehicle([FromBody] VehicleInput input) => service.CreateVehicleAsync(input);
    [HttpPost("drivers")] public Task<Driver> CreateDriver([FromBody] DriverInput input) => service.CreateDriverAsync(input);
    [HttpPost("drivers/{id}/bind")] public Task<Driver> Bind(Guid id, [FromQuery] Guid? vehicleId) => service.BindVehicleAsync(id, vehicleId);
    [HttpPost("rules")] public Task<PricingRule> CreateRule([FromBody] PricingRuleInput input) => service.CreatePricingRuleAsync(input);
    [HttpPost("organizations")] public Task<Organization> CreateOrg([FromQuery] string name, [FromQuery] string code, [FromQuery] Guid? parentId) => service.CreateOrganizationAsync(name, code, parentId);
    [HttpPost("users")] public Task<AppUser> CreateUser([FromBody] UserInput input) => service.CreateUserAsync(input);
    [HttpPost("users/{id}/active")] public Task<AppUser> UserActive(Guid id, [FromQuery] bool active) => service.SetUserActiveAsync(id, active);
    [HttpPost("dicts")] public Task<SysDictionary> UpsertDict([FromBody] DictInput input) => service.UpsertDictAsync(input);
    [HttpGet("dicts")] public Task<List<SysDictionary>> Dicts([FromQuery] string? category) => service.DictsAsync(category);
    [HttpGet("{kind}")] public Task<List<object>> Lists(string kind) => service.ListsAsync(kind);
    [HttpGet("waybills")] public Task<List<object>> Waybills([FromQuery] WaybillStatus? status) => service.WaybillsAsync(status);
    [HttpGet("logs")] public Task<PagedResult<OperationLog>> Logs([FromQuery] string? objectType, [FromQuery] string? operatorName, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int size = 50)
        => service.LogsAsync(objectType, operatorName, from, to, page, size);
}

[ApiController]
[Route("api/map")]
public class MapController : ControllerBase
{
    private readonly MapService service;
    public MapController(MapService service) => this.service = service;

    [HttpGet("config")] public object Config() => new { provider = "tianditu", configured = service.IsConfigured, keyPlaceholder = service.Placeholder, useRealRoute = service.UseRealRoute };
    [HttpGet("geocode")] public Task<MapProxyOutput> Geocode([FromQuery] string address) => service.GeocodeAsync(address);
    [HttpGet("proxy")] public Task<MapProxyOutput> Proxy([FromQuery] string url) => service.ProxyAsync(url);
    [HttpGet("route")] public async Task<RouteResult> Route([FromQuery] string from, [FromQuery] string to)
    {
        var real = await service.DriveRouteAsync(from, to);
        return real ?? new RouteResult(30m, 1.5m, false, "stable-estimate");
    }
}

// ---------- P1 REP 报表看板增强 (PRD V1.5) ----------

[ApiController]
[Route("api/reports")]
public class ReportsController : TmsControllerBase
{
    private readonly ReportService service;
    public ReportsController(ReportService service) => this.service = service;

    [HttpGet("overview")] public Task<OverviewDto> Overview([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? organizationId, [FromQuery] Guid? carrierId)
        => service.OverviewAsync(new ReportQuery(from, to, organizationId, carrierId));
    [HttpGet("carriers")] public Task<List<CarrierKpiDto>> Carriers([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? sortBy, [FromQuery] bool desc = true)
        => service.CarrierKpiAsync(new CarrierKpiQuery(from, to, sortBy ?? "onTimeRate", desc));
    [HttpGet("fees")] public Task<List<FeeAnalysisDto>> Fees([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? carrierId, [FromQuery] string dimension = "carrier")
        => service.FeeAnalysisAsync(new ReportQuery(from, to, null, carrierId), dimension);
    [HttpGet("export")] public Task<object> Export([FromQuery] string type, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? carrierId, [FromQuery] string? sortBy)
        => service.ExportAsync(type, new ReportQuery(from, to, null, carrierId), new CarrierKpiQuery(from, to, sortBy ?? "onTimeRate", true));
}

// ---------- P1 TRK 轨迹预警细化 (PRD V1.5) ----------

[ApiController]
[Route("api/track")]
public class TrackController : TmsControllerBase
{
    private readonly TrackService service;
    public TrackController(TrackService service) => this.service = service;

    [HttpGet("{waybillId}/replay")] public Task<TrackReplayDto> Replay(Guid waybillId) => service.ReplayAsync(waybillId);
    [HttpPost("warnings/scan")] public Task<ScanResultDto> Scan() => service.ScanAsync();
    [HttpGet("warnings")] public Task<List<WarningDto>> Warnings([FromQuery] WarningType? type, [FromQuery] WarningStatus? status, [FromQuery] Guid? waybillId)
        => service.WarningsAsync(new WarningQuery(type, status, waybillId));
    [HttpPost("warnings/{id}/ack")] public Task<WarningDto> Ack(Guid id) => service.AckAsync(id);
    [HttpPost("warnings/{id}/resolve")] public Task<WarningDto> Resolve(Guid id, [FromQuery] string? note) => service.ResolveAsync(id, note);
}

// ---------- P1 INT 扩展接口对接层 (PRD V1.5) ----------

[ApiController]
[Route("api/integrations")]
public class IntegrationsController : TmsControllerBase
{
    private readonly IntegrationService service;
    public IntegrationsController(IntegrationService service) => this.service = service;

    [HttpGet] public Task<List<EndpointDto>> Endpoints() => service.EndpointsAsync();
    [HttpPost] public Task<EndpointDto> Upsert([FromBody] EndpointInput input) => service.UpsertAsync(input);
    [HttpPost("{id}/toggle")] public Task<EndpointDto> Toggle(Guid id, [FromQuery] bool? enabled) => service.ToggleAsync(id, enabled);
    [HttpGet("logs")] public Task<List<IntegrationLogDto>> Logs([FromQuery] IntegrationSystem? system, [FromQuery] IntegrationStatus? status)
        => service.LogsAsync(new IntegrationLogQuery(system, status));
    // P4：真实 HTTP 适配器回显端点（仅供验收与联调，回显请求体与自定义头）
    [HttpPost("echo")]
    public object Echo([FromBody] JsonElement? body) => new
    {
        ok = true,
        echo = body?.ToString(),
        marker = Request.Headers["X-TMS-Marker"].FirstOrDefault(),
        method = Request.Method
    };
    [HttpPost("{id}/sync")] public Task<SyncResultDto> Sync(Guid id, [FromQuery] string? idempotencyKey, [FromBody] string? body)
        => service.SyncAsync(id, idempotencyKey ?? IdempotencyKey, body);
    [HttpPost("logs/{id}/retry")] public Task<SyncResultDto> Retry(Guid id) => service.RetryAsync(id);
}

// 一期增强补齐（P1 剩余项）：DIS-04 / TRK-01 / TRK-02 / FIN-02 / RPT-05
[ApiController]
[Route("api/enhance")]
public class EnhanceController : TmsControllerBase
{
    private readonly PhaseOneEnhanceService service;
    public EnhanceController(PhaseOneEnhanceService service) => this.service = service;

    // DIS-04 多点配载
    [HttpPost("loadplan/validate")] public Task<LoadPlanDto> ValidateLoadPlan([FromBody] LoadPlanInput input) => service.ValidateLoadPlanAsync(input);
    // TRK-01 定位接入
    [HttpPost("track/{waybillId}/point")] public Task<TrackPointDtoEx> ReportPoint(Guid waybillId, [FromBody] TrackPointInput input)
        => service.ReportPointAsync(waybillId, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet("track/{waybillId}/points")] public Task<List<TrackPointDtoEx>> Points(Guid waybillId) => service.PointsAsync(waybillId);
    // TRK-02 电子围栏
    [HttpPost("geofence/{waybillId}")] public Task<GeofenceDto> CreateGeofence(Guid waybillId, [FromBody] GeofenceInput input) => service.CreateGeofenceAsync(waybillId, input);
    [HttpGet("geofence/{waybillId}")] public Task<List<GeofenceDto>> Geofences(Guid waybillId) => service.GeofencesAsync(waybillId);
    [HttpPost("geofence/{waybillId}/check")] public Task<List<GeofenceEventDto>> CheckGeofence(Guid waybillId, [FromBody] GeofenceCheckInput input)
        => service.CheckGeofenceAsync(waybillId, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet("geofence/{waybillId}/events")] public Task<List<GeofenceEventDto>> GeofenceEvents(Guid waybillId) => service.GeofenceEventsAsync(waybillId);
    // FIN-02 费用试算对比
    [HttpPost("estimate")] public Task<EstimateDto> Estimate([FromBody] EstimateInput input) => service.EstimateAsync(input);
    [HttpPost("estimate/{id}/compare")] public Task<EstimateCompareDto> Compare(Guid id, [FromQuery] decimal finalAmount) => service.CompareAsync(id, finalAmount);
    [HttpGet("estimates")] public Task<List<EstimateDto>> Estimates([FromQuery] Guid? waybillId) => service.EstimatesAsync(waybillId);
    // RPT-05 周期邮件订阅
    [HttpPost("subscriptions")] public Task<SubscriptionDto> UpsertSubscription([FromBody] SubscriptionInput input) => service.UpsertSubscriptionAsync(input);
    [HttpGet("subscriptions")] public Task<List<SubscriptionDto>> Subscriptions() => service.SubscriptionsAsync();
    [HttpPost("subscriptions/{id}/toggle")] public Task<SubscriptionDto> ToggleSubscription(Guid id, [FromQuery] bool? active) => service.ToggleSubscriptionAsync(id, active);
    [HttpPost("subscriptions/send-due")] public Task<SendResultDto> SendDue([FromQuery] bool force = false) => service.SendDueAsync(force);
}

// ---------- P2 二期（PRD V2.0 增补：M1 绩效 / M2 门户 / M3 调度 / M4 财务集成）----------

[ApiController]
[Route("api/performance")]
public class PerformanceController : TmsControllerBase
{
    private readonly PerformanceService service;
    public PerformanceController(PerformanceService service) => this.service = service;

    [HttpGet("ranking")] public Task<List<PerformanceDto>> Ranking([FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] Guid? carrierId, [FromQuery] string? sortBy, [FromQuery] bool desc = true)
        => service.RankingAsync(new PerformanceQuery(from, to, carrierId, sortBy ?? "score", desc));
    [HttpGet("explain/{carrierId}")] public Task<PerformanceDto?> Explain(Guid carrierId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => service.ExplainAsync(carrierId, from, to);
    [HttpPost("calculate")] public Task<List<PerformanceDto>> Calculate([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? carrierId)
        => service.CalculateAsync(new PerformanceQuery(from, to, carrierId));
    [HttpGet("export")] public Task<object> Export([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? carrierId,
        [FromQuery] string? sortBy, [FromQuery] bool desc = true)
        => service.ExportAsync(new PerformanceQuery(from, to, carrierId, sortBy ?? "score", desc));
    [HttpGet("rules")] public PerformanceRuleDto Rules() => service.RulesAsync();
}

[ApiController]
[Route("api/portal")]
public class PortalController : TmsControllerBase
{
    private readonly PortalService service;
    public PortalController(PortalService service) => this.service = service;

    [HttpPost("orders")] public Task<TransportOrder> CreateOrder([FromBody] CreateOrderInput input)
        => service.CreateOrderAsync(input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet("orders")] public Task<List<PortalOrderDto>> Orders([FromQuery] string? keyword, [FromQuery] OrderStatus? status)
        => service.OrdersAsync(keyword, status);
    [HttpGet("orders/{id}")] public Task<object?> OrderDetail(Guid id) => service.OrderDetailAsync(id);
    [HttpGet("waybills/{id}/track")] public Task<PortalTrackDto> Track(Guid id) => service.TrackAsync(id);
    [HttpGet("waybills/{id}/points")] public Task<List<TrackPointDtoEx>> Points(Guid id) => service.PointsAsync(id);
    [HttpGet("waybills/{id}/fees")] public Task<PortalFeeDto> Fees(Guid id) => service.FeesAsync(id);
}

[ApiController]
[Route("api/scheduling")]
public class SchedulingController : TmsControllerBase
{
    private readonly SchedulingService service;
    public SchedulingController(SchedulingService service) => this.service = service;

    [HttpPost("suggest")] public Task<SuggestionDto> Suggest([FromBody] ScheduleSuggestInput input)
        => service.SuggestAsync(input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpPost("adopt/{suggestionId}")] public Task<Waybill> Adopt(Guid suggestionId, [FromBody] DispatchInput input)
        => service.AdoptAsync(suggestionId, input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet("suggestions")] public Task<List<SuggestionDto>> Suggestions() => service.SuggestionsAsync();
}

[ApiController]
[Route("api/invoices")]
public class InvoicesController : TmsControllerBase
{
    private readonly FinanceIntegrationService service;
    public InvoicesController(FinanceIntegrationService service) => this.service = service;

    [HttpPost] public Task<InvoiceDto> Create([FromBody] InvoiceInput input)
        => service.CreateAsync(input with { IdempotencyKey = input.IdempotencyKey ?? IdempotencyKey });
    [HttpGet] public Task<List<InvoiceDto>> Invoices([FromQuery] InvoiceStatus? status) => service.InvoicesAsync(status);
    [HttpPost("{id}/issue")] public Task<InvoiceDto> Issue(Guid id) => service.IssueAsync(id);
    [HttpPost("{id}/void")] public Task<InvoiceDto> Void(Guid id) => service.VoidAsync(id);
    [HttpPost("{id}/sync-ledger")] public Task<LedgerSyncDto> SyncLedger(Guid id, [FromQuery] string? idempotencyKey)
        => service.SyncLedgerAsync(id, idempotencyKey ?? IdempotencyKey);
    [HttpGet("{id}/sync-logs")] public Task<List<LedgerSyncDto>> SyncLogs(Guid id) => service.SyncLogsAsync(id);
}

// ---------- P3 运维探针 ----------

[ApiController]
[Route("api")]
public class OpsController : ControllerBase
{
    private readonly OpsService service;
    public OpsController(OpsService service) => this.service = service;

    [HttpGet("health/live")] public object Live() => service.Live();
    [HttpGet("health/ready")] public Task<object> Ready() => service.ReadyAsync();
    [HttpGet("ops/info")] public object Info() => service.Info();
    [HttpGet("ops/metrics")] public Task<object> Metrics() => service.MetricsAsync();
    [HttpGet("ops/mail-outbox")] public object MailOutbox() => service.MailOutbox();
}
