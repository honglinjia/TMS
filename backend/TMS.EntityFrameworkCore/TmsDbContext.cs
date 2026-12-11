using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TMS.Domain;
using TMS.Domain.Shared;

namespace TMS.EntityFrameworkCore;

public class TmsDbContext : DbContext
{
    public TmsDbContext(DbContextOptions<TmsDbContext> options) : base(options) { }

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Carrier> Carriers => Set<Carrier>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<SysDictionary> Dictionaries => Set<SysDictionary>();
    public DbSet<TransportOrder> Orders => Set<TransportOrder>();
    public DbSet<Waybill> Waybills => Set<Waybill>();
    public DbSet<WaybillNode> Nodes => Set<WaybillNode>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<ExceptionTicket> Exceptions => Set<ExceptionTicket>();
    public DbSet<FeeDetail> FeeDetails => Set<FeeDetail>();
    public DbSet<ReconciliationStatement> Statements => Set<ReconciliationStatement>();
    public DbSet<OperationLog> OperationLogs => Set<OperationLog>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<TimetablePreset> TimetablePresets => Set<TimetablePreset>();
    public DbSet<WarningRecord> Warnings => Set<WarningRecord>();
    public DbSet<IntegrationEndpoint> IntegrationEndpoints => Set<IntegrationEndpoint>();
    public DbSet<IntegrationLog> IntegrationLogs => Set<IntegrationLog>();
    public DbSet<TrackPoint> TrackPoints => Set<TrackPoint>();
    public DbSet<Geofence> Geofences => Set<Geofence>();
    public DbSet<GeofenceEventRecord> GeofenceEvents => Set<GeofenceEventRecord>();
    public DbSet<FeeEstimate> FeeEstimates => Set<FeeEstimate>();
    public DbSet<ReportSubscription> ReportSubscriptions => Set<ReportSubscription>();
    public DbSet<CarrierPerformance> CarrierPerformances => Set<CarrierPerformance>();
    public DbSet<DispatchSuggestion> DispatchSuggestions => Set<DispatchSuggestion>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<LedgerSyncLog> LedgerSyncLogs => Set<LedgerSyncLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<TransportOrder>(e => { e.HasIndex(x => x.OrderNo).IsUnique(); e.HasIndex(x => x.IdempotencyKey); });
        b.Entity<Waybill>(e => { e.HasIndex(x => x.WaybillNo).IsUnique(); e.HasIndex(x => x.OrderId); });
        b.Entity<ExceptionTicket>(e => { e.HasIndex(x => x.TicketNo).IsUnique(); e.HasIndex(x => x.WaybillId); });
        b.Entity<ReconciliationStatement>(e => e.HasIndex(x => x.StatementNo).IsUnique());
        b.Entity<WaybillNode>(e => e.HasIndex(x => x.WaybillId));
        b.Entity<FeeDetail>(e => e.HasIndex(x => x.WaybillId));
        b.Entity<Attachment>(e => { e.HasIndex(x => x.WaybillId); e.HasIndex(x => x.ExceptionId); });
        b.Entity<OperationLog>(e => { e.HasIndex(x => x.ObjectType); e.HasIndex(x => x.Time); });
        b.Entity<IdempotencyRecord>(e => e.HasIndex(x => new { x.Key, x.Scope }).IsUnique());
        b.Entity<Notification>(e => e.HasIndex(x => x.Recipient));
        b.Entity<AppUser>(e => e.HasIndex(x => x.UserName).IsUnique());
        b.Entity<Carrier>(e => e.HasIndex(x => x.Name).IsUnique());
        b.Entity<Vehicle>(e => e.HasIndex(x => x.PlateNo).IsUnique());
        b.Entity<WarningRecord>(e => { e.HasIndex(x => x.WaybillId); e.HasIndex(x => x.Fingerprint).IsUnique(); e.HasIndex(x => x.Status); });
        b.Entity<IntegrationEndpoint>(e => e.HasIndex(x => x.System).IsUnique());
        b.Entity<IntegrationLog>(e => { e.HasIndex(x => x.EndpointId); e.HasIndex(x => x.ExecutedTime); });
        b.Entity<TrackPoint>(e => { e.HasIndex(x => x.WaybillId); e.HasIndex(x => x.IdempotencyKey).IsUnique(); });
        b.Entity<Geofence>(e => e.HasIndex(x => x.WaybillId));
        b.Entity<GeofenceEventRecord>(e => e.HasIndex(x => x.GeofenceId));
        b.Entity<FeeEstimate>(e => { e.HasIndex(x => x.OrderId); e.HasIndex(x => x.WaybillId); });
        b.Entity<ReportSubscription>(e => e.HasIndex(x => x.Status));
        b.Entity<CarrierPerformance>(e => { e.HasIndex(x => x.CarrierId); e.HasIndex(x => new { x.CarrierId, x.PeriodStart, x.PeriodEnd, x.RuleVersion }).IsUnique(); });
        b.Entity<DispatchSuggestion>(e => { e.HasIndex(x => x.OrderId); e.HasIndex(x => x.IdempotencyKey).IsUnique(); });
        b.Entity<Invoice>(e => { e.HasIndex(x => x.StatementId); e.HasIndex(x => x.InvoiceNo).IsUnique(); });
        b.Entity<LedgerSyncLog>(e => { e.HasIndex(x => x.InvoiceId); e.HasIndex(x => x.IdempotencyKey).IsUnique(); });
    }
}

public static class DbInitializer
{
    public static string Hash(string password) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("tms::" + password)));

    public static async Task SeedAsync(TmsDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        if (await db.Users.AnyAsync()) return;

        var org = new Organization { Id = Guid.NewGuid(), Name = "示例物流有限公司", Code = "HQ" };
        db.Organizations.Add(org);

        var users = new[]
        {
            new AppUser { UserName = "admin", DisplayName = "系统管理员", Role = UserRole.Admin, PasswordHash = Hash("123456"), OrganizationId = org.Id },
            new AppUser { UserName = "dispatcher", DisplayName = "调度员", Role = UserRole.Dispatcher, PasswordHash = Hash("123456"), OrganizationId = org.Id },
            new AppUser { UserName = "customer", DisplayName = "货主客服", Role = UserRole.Customer, PasswordHash = Hash("123456"), OrganizationId = org.Id },
            new AppUser { UserName = "carrier", DisplayName = "承运商管理员", Role = UserRole.Carrier, PasswordHash = Hash("123456"), OrganizationId = org.Id },
            new AppUser { UserName = "driver", DisplayName = "司机", Role = UserRole.Driver, PasswordHash = Hash("123456"), OrganizationId = org.Id },
            new AppUser { UserName = "finance", DisplayName = "财务人员", Role = UserRole.Finance, PasswordHash = Hash("123456"), OrganizationId = org.Id }
        };
        db.Users.AddRange(users);

        var carrier1 = new Carrier
        {
            Id = Guid.NewGuid(), Name = "顺达运输", LicenseNo = "Lic-001", LicenseExpiry = DateTime.Now.AddYears(2),
            Status = CarrierStatus.Active, ContractStart = DateTime.Now.AddMonths(-6), ContractEnd = DateTime.Now.AddYears(1),
            AllowedVehicleTypes = "厢式货车,高栏车", OnTimeRate = 0.96m, BasePrice = 1.0m
        };
        var carrier2 = new Carrier
        {
            Id = Guid.NewGuid(), Name = "快捷物流", LicenseNo = "Lic-002", LicenseExpiry = DateTime.Now.AddYears(1),
            Status = CarrierStatus.Active, ContractStart = DateTime.Now.AddMonths(-3), ContractEnd = DateTime.Now.AddYears(1),
            AllowedVehicleTypes = "厢式货车", OnTimeRate = 0.92m, BasePrice = 1.05m
        };
        var carrierExpired = new Carrier
        {
            Id = Guid.NewGuid(), Name = "已过期承运商", LicenseNo = "Lic-003", LicenseExpiry = DateTime.Now.AddDays(-10),
            Status = CarrierStatus.Expired, ContractStart = DateTime.Now.AddYears(-1), ContractEnd = DateTime.Now.AddDays(-10),
            AllowedVehicleTypes = "厢式货车", OnTimeRate = 0.8m, BasePrice = 1.0m
        };
        db.Carriers.AddRange(carrier1, carrier2, carrierExpired);

        var vehicle1 = new Vehicle
        {
            Id = Guid.NewGuid(), PlateNo = "粤A12345", VehicleType = "厢式货车", MaxWeight = 10, MaxVolume = 60,
            InspectionExpiry = DateTime.Now.AddMonths(8), InsuranceExpiry = DateTime.Now.AddMonths(10), CarrierId = carrier1.Id
        };
        var vehicle2 = new Vehicle
        {
            Id = Guid.NewGuid(), PlateNo = "粤B67890", VehicleType = "高栏车", MaxWeight = 30, MaxVolume = 120,
            InspectionExpiry = DateTime.Now.AddMonths(6), InsuranceExpiry = DateTime.Now.AddMonths(9), CarrierId = carrier2.Id
        };
        var vehicle3 = new Vehicle
        {
            Id = Guid.NewGuid(), PlateNo = "粤C11111", VehicleType = "厢式货车", MaxWeight = 8, MaxVolume = 40,
            InspectionExpiry = DateTime.Now.AddDays(-5), InsuranceExpiry = DateTime.Now.AddMonths(3), CarrierId = carrier1.Id
        };
        db.Vehicles.AddRange(vehicle1, vehicle2, vehicle3);

        var driver1 = new Driver { Id = Guid.NewGuid(), Name = "张师傅", Phone = "13800000001", CarrierId = carrier1.Id, VehicleId = vehicle1.Id, UserId = users[4].Id };
        var driver2 = new Driver { Id = Guid.NewGuid(), Name = "李师傅", Phone = "13800000002", CarrierId = carrier2.Id, VehicleId = vehicle2.Id };
        db.Drivers.AddRange(driver1, driver2);
        users[4].CarrierId = carrier1.Id;
        users[4].VehicleId = vehicle1.Id;
        users[3].CarrierId = carrier1.Id;

        var rules = new[]
        {
            new PricingRule { Name = "线路包干-广州至深圳", FeeType = FeeType.LineFlat, ConfigJson = JsonSerializer.Serialize(new { from = "广州", to = "深圳", amount = 1200.00m }), EffectiveFrom = DateTime.Now.AddMonths(-6), TaxIncluded = true },
            new PricingRule { Name = "重量计费标准", FeeType = FeeType.Weight, ConfigJson = JsonSerializer.Serialize(new { pricePerTon = 300.00m }), EffectiveFrom = DateTime.Now.AddMonths(-6), TaxIncluded = true },
            new PricingRule { Name = "里程计费标准", FeeType = FeeType.Mileage, ConfigJson = JsonSerializer.Serialize(new { pricePerKm = 3.5m }), EffectiveFrom = DateTime.Now.AddMonths(-6), TaxIncluded = true },
            new PricingRule { Name = "等待费标准", FeeType = FeeType.Waiting, ConfigJson = JsonSerializer.Serialize(new { pricePerHour = 50.00m }), EffectiveFrom = DateTime.Now.AddMonths(-6), TaxIncluded = true },
            new PricingRule { Name = "阶梯价示例", FeeType = FeeType.Tiered, ConfigJson = JsonSerializer.Serialize(new object[] { new { min = 0m, max = 3m, price = 320m }, new { min = 3m, max = 100m, price = 300m } }), EffectiveFrom = DateTime.Now.AddMonths(-6), TaxIncluded = true }
        };
        db.PricingRules.AddRange(rules);

        var dicts = new List<SysDictionary>();
        foreach (var (code, label) in new[] { ("Delay", "延误"), ("Deviation", "偏航"), ("CargoDamage", "货损"), ("Rejection", "拒收"), ("VehicleFailure", "车辆故障") })
            dicts.Add(new SysDictionary { Category = "ExceptionType", Code = code, Label = label, Sort = dicts.Count });
        foreach (var (code, label) in new[] { ("厢式货车", "厢式货车"), ("高栏车", "高栏车"), ("平板车", "平板车"), ("冷藏车", "冷藏车") })
            dicts.Add(new SysDictionary { Category = "VehicleType", Code = code, Label = label, Sort = dicts.Count });
        db.Dictionaries.AddRange(dicts);

        var order = new TransportOrder
        {
            OrderNo = "ORD-DEMO-001", CustomerName = "示例客户", GoodsName = "电子产品", Weight = 3.2m, Volume = 12.5m,
            PickupAddress = "广州市天河区", PickupWindowStart = DateTime.Now.AddDays(1).Date.AddHours(9), PickupWindowEnd = DateTime.Now.AddDays(1).Date.AddHours(12),
            DeliveryAddress = "深圳市南山区", DeliveryWindowStart = DateTime.Now.AddDays(1).Date.AddHours(16), DeliveryWindowEnd = DateTime.Now.AddDays(1).Date.AddHours(20),
            VehicleType = "厢式货车", ReferenceRate = 1200, Status = OrderStatus.Approved, Creator = "customer", Reviewer = "admin", ReviewTime = DateTime.Now,
            IdempotencyKey = "seed-order-001", Fingerprint = "seed:ORD-DEMO-001", EstimatedFee = 1200
        };
        db.Orders.Add(order);

        var waybill = new Waybill
        {
            WaybillNo = "WB-DEMO-001", OrderId = order.Id, CarrierId = carrier1.Id, VehicleId = vehicle1.Id, DriverId = driver1.Id,
            Route = "广州 → 深圳", Status = WaybillStatus.Dispatched, PlannedArrivalTime = order.DeliveryWindowEnd,
            AcceptedTime = DateTime.Now, Creator = "dispatcher", IdempotencyKey = "seed-waybill-001", TotalFee = 1200
        };
        db.Waybills.Add(waybill);

        db.Notifications.Add(new Notification { Type = "Dispatch", Recipient = "carrier", Title = "新派车任务", Content = $"运单 {waybill.WaybillNo} 已派车，请及时接单。", RelatedId = waybill.Id });

        // P1 INT-01：默认 4 类外部接口（Mock 模式，口径草案 §6）
        db.IntegrationEndpoints.AddRange(
            new IntegrationEndpoint { Name = "ERP 订单/对账同步", System = IntegrationSystem.ERP, Direction = IntegrationDirection.Outbound, Endpoint = "https://erp.example.com/api/tms", Protocol = "HTTPS/JSON · OAuth2", Frequency = "变更触发 + 每日 02:00 全量对账", Owner = "ERP 提供方", UseMock = true },
            new IntegrationEndpoint { Name = "WMS 出入库事件", System = IntegrationSystem.WMS, Direction = IntegrationDirection.Inbound, Endpoint = "https://wms.example.com/api/events", Protocol = "HTTPS/JSON · API Key", Frequency = "事件实时推送", Owner = "仓储提供方", UseMock = true },
            new IntegrationEndpoint { Name = "GPS 定位推送", System = IntegrationSystem.GPS, Direction = IntegrationDirection.Inbound, Endpoint = "https://gps.example.com/api/positions", Protocol = "MQTT/HTTPS · 设备证书", Frequency = "30 秒/点，停传 5 分钟告警", Owner = "定位服务商", UseMock = true },
            new IntegrationEndpoint { Name = "财务付款回传", System = IntegrationSystem.Finance, Direction = IntegrationDirection.Outbound, Endpoint = "https://fin.example.com/api/payments", Protocol = "SFTP CSV / REST · 双向证书", Frequency = "对账确认后 T+1", Owner = "财务系统提供方", UseMock = true }
        );
        await db.SaveChangesAsync();
    }
}
