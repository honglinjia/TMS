using Microsoft.AspNetCore.Http;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TMS.Application;

public abstract class TmsServiceBase
{
    protected readonly TmsDbContext db;
    protected readonly IHttpContextAccessor http;
    private static readonly JsonSerializerOptions JsonOpt = new() { PropertyNameCaseInsensitive = true };

    protected TmsServiceBase(TmsDbContext db, IHttpContextAccessor http)
    {
        this.db = db; this.http = http;
    }

    /// <summary>
    /// 当前操作者：优先从 Authorization: Bearer JWT 解析（P3 真实鉴权），
    /// 无 token 时回退 X-User-Id（兼容演示与验收脚本）。RequireJwt=true 时强制校验。
    /// </summary>
    protected string UserName
    {
        get
        {
            var ctx = http.HttpContext;
            var jwt = ctx?.RequestServices.GetService(typeof(JwtTokenService)) as JwtTokenService;
            var auth = ctx?.Request.Headers["Authorization"].FirstOrDefault();
            string? name = null;
            if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                name = jwt?.Validate(auth[7..].Trim());
            if (name is not null) return name;
            if (jwt?.RequireJwt == true)
                throw new TmsBusinessException("AUTH_401", "登录已失效或未登录", "请重新登录后再操作。");
            return ctx?.Request.Headers["X-User-Id"].FirstOrDefault() ?? "system";
        }
    }

    protected string Source =>
        http.HttpContext?.Request.Headers["X-Source"].FirstOrDefault() ?? "web";

    protected async Task<AppUser> CurrentUserAsync()
    {
        var name = UserName;
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == name && u.IsActive);
        return user ?? throw new TmsBusinessException("AUTH_001", "用户不存在或未激活", "请重新登录后再操作。");
    }

    protected async Task LogAsync(string objectType, string objectId, string action, object? before, object? after, string? errorCode = null)
    {
        db.OperationLogs.Add(new OperationLog
        {
            ObjectType = objectType, ObjectId = objectId, Action = action,
            Operator = UserName, Time = DateTime.Now, Source = Source,
            BeforeValue = before is null ? null : JsonSerializer.Serialize(before, JsonOpt),
            AfterValue = after is null ? null : JsonSerializer.Serialize(after, JsonOpt),
            ErrorCode = errorCode
        });
        await db.SaveChangesAsync();
    }

    /// <summary>PRD 通用规则：同一幂等键重复提交只生效一次，返回首次结果。</summary>
    protected async Task<T> IdempotentAsync<T>(string scope, string? key, Func<Task<T>> action)
    {
        if (string.IsNullOrWhiteSpace(key)) return await action();
        var existing = await db.IdempotencyRecords.FirstOrDefaultAsync(x => x.Key == key && x.Scope == scope);
        if (existing is not null)
        {
            var hit = JsonSerializer.Deserialize<T>(existing.ResponseJson, JsonOpt);
            if (hit is not null) return hit;
        }
        var result = await action();
        db.IdempotencyRecords.Add(new IdempotencyRecord
        {
            Key = key, Scope = scope, ResponseJson = JsonSerializer.Serialize(result, JsonOpt), Creator = UserName
        });
        await db.SaveChangesAsync();
        return result;
    }

    protected string NextNo(string prefix, Guid id) => $"{prefix}-{DateTime.Now:yyyyMMdd}-{id.ToString("N")[..6].ToUpperInvariant()}";

    protected async Task NotifyAsync(string type, string recipient, string title, string content, Guid? relatedId = null)
    {
        db.Notifications.Add(new Notification { Type = type, Recipient = recipient, Title = title, Content = content, RelatedId = relatedId });
        await db.SaveChangesAsync();
    }

    /// <summary>PRD 表 3-3 / 通用“数据范围”：跨范围查询返回空而非报错。</summary>
    protected async Task<IQueryable<Waybill>> ScopedWaybillsAsync()
    {
        var user = await CurrentUserAsync();
        var q = db.Waybills.AsQueryable();
        q = user.Role switch
        {
            UserRole.Driver => q.Where(w => w.DriverId != null && db.Drivers.Any(d => d.Id == w.DriverId && d.UserId == user.Id) || w.CarrierId == user.CarrierId),
            UserRole.Carrier => q.Where(w => w.CarrierId == user.CarrierId),
            UserRole.Customer => q.Where(w => db.Orders.Any(o => o.Id == w.OrderId && o.Creator == user.UserName)),
            _ => q
        };
        return q;
    }

    protected async Task<IQueryable<TransportOrder>> ScopedOrdersAsync()
    {
        var user = await CurrentUserAsync();
        var q = db.Orders.AsQueryable();
        if (user.Role == UserRole.Customer)
            q = q.Where(o => o.Creator == user.UserName || o.CustomerId == user.Id);
        return q;
    }

    protected async Task EnsurePermissionAsync(params UserRole[] roles)
    {
        var user = await CurrentUserAsync();
        if (!roles.Contains(user.Role))
            throw new TmsBusinessException("AUTH_403", "当前角色无权执行此操作", "请联系管理员配置权限，或使用有权限的账号操作。");
    }
}
