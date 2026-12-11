using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace TMS.Application;

/// <summary>PRD 表 4-6 / 4-7：CAR-01~04、SYS-01~04</summary>
public class MasterDataService : TmsServiceBase
{
    public MasterDataService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    // CAR-01 准入与资质
    public async Task<Carrier> CreateCarrierAsync(CarrierInput input)
    {
        await EnsurePermissionAsync(UserRole.Admin, UserRole.Dispatcher);
        if (input.LicenseExpiry < DateTime.Now)
            throw new TmsBusinessException("CAR_EXPIRED", "证照已过期，无法准入", "请更新证照有效期。");
        var c = new Carrier
        {
            Name = input.Name, LicenseNo = input.LicenseNo, LicenseExpiry = input.LicenseExpiry,
            ContractStart = input.ContractStart, ContractEnd = input.ContractEnd,
            AllowedVehicleTypes = input.AllowedVehicleTypes, BasePrice = input.BasePrice,
            Status = CarrierStatus.Active, Creator = UserName
        };
        db.Carriers.Add(c);
        await db.SaveChangesAsync();
        await LogAsync("Carrier", c.Id.ToString(), "Create", null, c);
        return c;
    }

    public async Task<Carrier> SetCarrierStatusAsync(Guid id, CarrierStatus status)
    {
        var c = await db.Carriers.FindAsync(id) ?? throw new TmsBusinessException("CAR_404", "承运商不存在", "请刷新后重试。");
        var before = new { c.Status };
        c.Status = status;
        await db.SaveChangesAsync();
        await LogAsync("Carrier", id.ToString(), "StatusChange", before, new { c.Status });
        return c;
    }

    // CAR-02 合同与价格表（定价规则即价格表）
    public async Task<PricingRule> CreatePricingRuleAsync(PricingRuleInput input)
    {
        await EnsurePermissionAsync(UserRole.Admin, UserRole.Finance);
        if (input.EffectiveTo.HasValue && input.EffectiveTo <= input.EffectiveFrom)
            throw new TmsBusinessException("SYS_TIME_001", "规则生效结束时间必须晚于开始时间", "请调整生效时间。");
        var previous = await db.PricingRules.Where(r => r.FeeType == input.FeeType && r.IsActive).OrderByDescending(r => r.Version).FirstOrDefaultAsync();
        var rule = new PricingRule
        {
            Name = input.Name, FeeType = input.FeeType, ConfigJson = input.ConfigJson,
            EffectiveFrom = input.EffectiveFrom, EffectiveTo = input.EffectiveTo,
            TaxIncluded = input.TaxIncluded, Version = (previous?.Version ?? 0) + 1, Creator = UserName
        };
        if (previous is not null) { previous.IsActive = false; previous.EffectiveTo = input.EffectiveFrom.AddSeconds(-1); }
        db.PricingRules.Add(rule);
        await db.SaveChangesAsync();
        await LogAsync("PricingRule", rule.Id.ToString(), "Create", previous is null ? null : new { previous.Version, previous.IsActive }, new { rule.Version, rule.EffectiveFrom });
        return rule;
    }

    // CAR-03 车辆档案
    public async Task<Vehicle> CreateVehicleAsync(VehicleInput input)
    {
        if (input.InspectionExpiry < DateTime.Now || input.InsuranceExpiry < DateTime.Now)
            throw new TmsBusinessException("CAR_VEHICLE_001", "年检或保险已过期，无法建档", "请更新有效期后重试。");
        if (await db.Vehicles.AnyAsync(v => v.PlateNo == input.PlateNo))
            throw new TmsBusinessException("CAR_VEHICLE_002", "车牌已存在", "请核对车牌号。");
        var v = new Vehicle
        {
            PlateNo = input.PlateNo, VehicleType = input.VehicleType, MaxWeight = input.MaxWeight,
            MaxVolume = input.MaxVolume, InspectionExpiry = input.InspectionExpiry,
            InsuranceExpiry = input.InsuranceExpiry, CarrierId = input.CarrierId, Creator = UserName
        };
        db.Vehicles.Add(v);
        await db.SaveChangesAsync();
        await LogAsync("Vehicle", v.Id.ToString(), "Create", null, v);
        return v;
    }

    // CAR-04 司机绑定与解绑
    public async Task<Driver> CreateDriverAsync(DriverInput input)
    {
        var d = new Driver
        {
            Name = input.Name, Phone = input.Phone, CarrierId = input.CarrierId,
            VehicleId = input.VehicleId, UserId = input.UserId, Creator = UserName
        };
        db.Drivers.Add(d);
        await db.SaveChangesAsync();
        await LogAsync("Driver", d.Id.ToString(), "Create", null, d);
        return d;
    }

    public async Task<Driver> BindVehicleAsync(Guid driverId, Guid? vehicleId)
    {
        var d = await db.Drivers.FindAsync(driverId) ?? throw new TmsBusinessException("CAR_404", "司机不存在", "请刷新后重试。");
        var before = new { d.VehicleId };
        d.VehicleId = vehicleId;
        await db.SaveChangesAsync();
        await LogAsync("Driver", driverId.ToString(), vehicleId.HasValue ? "BindVehicle" : "UnbindVehicle", before, new { d.VehicleId });
        return d;
    }

    // SYS-01 组织管理
    public async Task<Organization> CreateOrganizationAsync(string name, string code, Guid? parentId)
    {
        await EnsurePermissionAsync(UserRole.Admin);
        var o = new Organization { Name = name, Code = code, ParentId = parentId, Creator = UserName };
        db.Organizations.Add(o);
        await db.SaveChangesAsync();
        await LogAsync("Organization", o.Id.ToString(), "Create", null, o);
        return o;
    }

    // SYS-02 角色权限（用户角色配置）
    public async Task<AppUser> CreateUserAsync(UserInput input)
    {
        await EnsurePermissionAsync(UserRole.Admin);
        if (await db.Users.AnyAsync(u => u.UserName == input.UserName))
            throw new TmsBusinessException("SYS_USER_001", "用户名已存在", "请更换用户名。");
        var u = new AppUser
        {
            UserName = input.UserName, DisplayName = input.DisplayName,
            PasswordHash = DbInitializer.Hash(input.Password), Role = input.Role,
            OrganizationId = input.OrganizationId, CarrierId = input.CarrierId, Creator = UserName
        };
        db.Users.Add(u);
        await db.SaveChangesAsync();
        await LogAsync("AppUser", u.Id.ToString(), "Create", null, new { u.UserName, u.Role });
        return u;
    }

    public async Task<AppUser> SetUserActiveAsync(Guid id, bool active)
    {
        var u = await db.Users.FindAsync(id) ?? throw new TmsBusinessException("SYS_USER_404", "用户不存在", "请刷新后重试。");
        var before = new { u.IsActive };
        u.IsActive = active;
        await db.SaveChangesAsync();
        await LogAsync("AppUser", id.ToString(), active ? "Enable" : "Disable", before, new { u.IsActive });
        return u;
    }

    // SYS-03 字典与参数
    public async Task<SysDictionary> UpsertDictAsync(DictInput input)
    {
        var existing = await db.Dictionaries.FirstOrDefaultAsync(d => d.Category == input.Category && d.Code == input.Code);
        if (existing is null)
        {
            existing = new SysDictionary { Category = input.Category, Code = input.Code, Creator = UserName };
            db.Dictionaries.Add(existing);
        }
        existing.Label = input.Label; existing.Extra = input.Extra; existing.Sort = input.Sort;
        await db.SaveChangesAsync();
        await LogAsync("SysDictionary", existing.Id.ToString(), "Upsert", null, new { input.Category, input.Code, input.Label });
        return existing;
    }

    public Task<List<SysDictionary>> DictsAsync(string? category) =>
        db.Dictionaries.Where(d => category == null || d.Category == category).OrderBy(d => d.Sort).ToListAsync();

    // SYS-04 操作日志（按对象、人员、时间检索）
    public async Task<PagedResult<OperationLog>> LogsAsync(string? objectType, string? operatorName, DateTime? from, DateTime? to, int page = 1, int size = 50)
    {
        var q = db.OperationLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(objectType)) q = q.Where(l => l.ObjectType.Contains(objectType));
        if (!string.IsNullOrWhiteSpace(operatorName)) q = q.Where(l => l.Operator == operatorName);
        if (from.HasValue) q = q.Where(l => l.Time >= from.Value);
        if (to.HasValue) q = q.Where(l => l.Time <= to.Value);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(l => l.Time).Skip((page - 1) * size).Take(size).ToListAsync();
        return new PagedResult<OperationLog>(items, total, page, size);
    }

    public Task<List<object>> ListsAsync(string kind) => kind switch
    {
        "carriers" => db.Carriers.Select(c => (object)c).ToListAsync(),
        "vehicles" => db.Vehicles.Select(v => (object)v).ToListAsync(),
        "drivers" => db.Drivers.Select(d => (object)d).ToListAsync(),
        "users" => db.Users.Select(u => new { u.Id, u.UserName, u.DisplayName, u.Role, u.OrganizationId, u.CarrierId, u.IsActive }).Cast<object>().ToListAsync(),
        "organizations" => db.Organizations.Select(o => (object)o).ToListAsync(),
        "rules" => db.PricingRules.Select(r => (object)r).ToListAsync(),
        "notifications" => db.Notifications.OrderByDescending(n => n.CreationTime).Select(n => (object)n).ToListAsync(),
        _ => Task.FromResult(new List<object>())
    };

    public Task<List<object>> ExceptionsAsync(ExceptionStatus? status)
        => db.Exceptions.Where(e => status == null || e.Status == status).OrderByDescending(e => e.CreationTime)
            .Select(e => (object)e).ToListAsync();

    public Task<List<object>> WaybillsAsync(WaybillStatus? status)
        => db.Waybills.Where(w => status == null || w.Status == status).OrderByDescending(w => w.CreationTime)
            .Select(w => (object)w).ToListAsync();

    public Task<List<object>> StatementsAsync()
        => db.Statements.OrderByDescending(s => s.CreationTime).Select(s => (object)s).Cast<object>().ToListAsync();
}

/// <summary>PRD 表 5-1 天地图：Key 服务端代理，前端仅占位，禁止未合规地图源。</summary>
public class MapService
{
    private readonly IConfiguration config;
    private readonly IHttpClientFactory httpFactory;
    private static readonly string[] AllowedHosts = ["api.tianditu.gov.cn", "server.tianditu.gov.cn", "t0.tianditu.gov.cn", "t1.tianditu.gov.cn", "t2.tianditu.gov.cn", "t3.tianditu.gov.cn", "t4.tianditu.gov.cn", "t5.tianditu.gov.cn", "t6.tianditu.gov.cn", "t7.tianditu.gov.cn"];

    public MapService(IConfiguration config, IHttpClientFactory httpFactory)
    {
        this.config = config; this.httpFactory = httpFactory;
    }

    public string Placeholder => "请在天地图开放平台申请后替换本占位";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(config["TmsMap:Key"]) && config["TmsMap:Key"] != Placeholder;
    public bool UseRealRoute => bool.TryParse(config["TmsMap:UseRealRoute"], out var r) && r;

    public async Task<MapProxyOutput> ProxyAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !AllowedHosts.Contains(uri.Host))
            return new MapProxyOutput(false, "仅允许代理天地图 HTTPS 服务，已拒绝该地址", null);
        if (!IsConfigured)
            return new MapProxyOutput(false, "天地图 Key 未配置（服务端占位），请由使用方申请后写入服务端配置", null);
        var key = config["TmsMap:Key"]!;
        var builder = new UriBuilder(uri);
        var query = System.Web.HttpUtility.ParseQueryString(builder.Query);
        query["tk"] = key;
        builder.Query = query.ToString()!;
        try
        {
            var client = httpFactory.CreateClient();
            var resp = await client.GetAsync(builder.Uri);
            var body = await resp.Content.ReadAsStringAsync();
            var message = resp.IsSuccessStatusCode ? null : $"天地图返回 {(int)resp.StatusCode}";
            if (!resp.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(body))
                message += "：" + (body.Length > 240 ? body[..240] : body);
            return new MapProxyOutput(resp.IsSuccessStatusCode, message, body);
        }
        catch (Exception ex)
        {
            return new MapProxyOutput(false, "天地图服务暂不可用：" + ex.Message, null);
        }
    }

    public Task<MapProxyOutput> GeocodeAsync(string address) =>
        ProxyAsync("https://api.tianditu.gov.cn/geocoder?ds=" + Uri.EscapeDataString("{\"keyWord\":\"" + address.Replace("\"", "") + "\"}"));

    /// <summary>
    /// P3 路径规划：地理编码起终点 → 天地图驾车路径，解析出里程与时长。
    /// 任一步失败返回 null，由调用方回退稳定估算，保证业务链路不受外部服务影响。
    /// </summary>
    public async Task<RouteResult?> DriveRouteAsync(string from, string to)
    {
        if (!IsConfigured) return null;
        try
        {
            var fromGeo = await GeocodeAsync(from);
            var toGeo = await GeocodeAsync(to);
            if (!fromGeo.Success || !toGeo.Success || fromGeo.Body is null || toGeo.Body is null) return null;
            var a = ParseLocation(fromGeo.Body); var b = ParseLocation(toGeo.Body);
            if (a is null || b is null) return null;
            var post = JsonSerializer.Serialize(new { from = a, to = b, type = "drive" });
            var drive = await ProxyAsync("https://api.tianditu.gov.cn/drive?postStr=" + Uri.EscapeDataString(post) + "&type=json");
            if (!drive.Success || drive.Body is null) return null;
            var (km, hours) = ParseDrive(drive.Body);
            if (km <= 0) return null;
            return new RouteResult(Math.Round(km, 1), Math.Round(hours, 1), true, "tianditu-drive");
        }
        catch { return null; }
    }

    private static string? ParseLocation(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("status", out var st) && st.GetString() != "0") return null;
            var loc = root.TryGetProperty("location", out var l) ? l : root.GetProperty("result").GetProperty("location");
            var lng = loc.GetProperty("lng").GetDecimal(); var lat = loc.GetProperty("lat").GetDecimal();
            return $"{lat},{lng}";
        }
        catch { return null; }
    }

    private static (decimal km, decimal hours) ParseDrive(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("status", out var st) && st.GetString() != "0") return (0, 0);
            var result = root.TryGetProperty("result", out var r) ? r : root;
            decimal distance = 0, duration = 0;
            if (result.TryGetProperty("distance", out var d)) distance = d.GetDecimal();
            if (result.TryGetProperty("duration", out var t)) duration = t.GetDecimal();
            if (distance <= 0 && result.TryGetProperty("routes", out var routes) && routes.GetArrayLength() > 0)
            {
                var first = routes[0];
                if (first.TryGetProperty("distance", out var d2)) distance = d2.GetDecimal();
                if (first.TryGetProperty("duration", out var t2)) duration = t2.GetDecimal();
            }
            return (distance / 1000m, duration / 3600m);
        }
        catch { return (0, 0); }
    }
}

public class AuthService
{
    private readonly TmsDbContext db;
    private readonly JwtTokenService jwt;
    public AuthService(TmsDbContext db, JwtTokenService jwt) { this.db = db; this.jwt = jwt; }

    public async Task<LoginOutput> LoginAsync(LoginInput input)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == input.UserName && u.IsActive);
        if (user is null || user.PasswordHash != DbInitializer.Hash(input.Password))
            throw new TmsBusinessException("AUTH_001", "用户名或密码错误", "请检查账号密码后重试，忘记密码请联系管理员。");
        // P3：签发带签名与有效期的真实 JWT；前端以 Authorization: Bearer <token> 调用。
        var token = jwt.Create(user.UserName, user.Role.ToString(), user.CarrierId, user.VehicleId);
        return new LoginOutput(user.UserName, user.DisplayName, user.Role.ToString(), user.CarrierId, user.VehicleId, token);
    }
}
