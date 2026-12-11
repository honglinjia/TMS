using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>PRD V1.5 增补：INT-01~05 扩展接口对接层。Mock 适配器 + 幂等 + 指数退避重试（口径 §6）。</summary>
public class IntegrationService : TmsServiceBase
{
    private static readonly int[] BackoffMinutes = [1, 5, 15, 60, 300];
    private readonly IHttpClientFactory httpFactory;

    public IntegrationService(TmsDbContext db, IHttpContextAccessor http, IHttpClientFactory httpFactory) : base(db, http)
        => this.httpFactory = httpFactory;

    private sealed record CallOutcome(bool Success, string Body, string? Error);

    /// <summary>INT-01 接口列表。</summary>
    public async Task<List<EndpointDto>> EndpointsAsync()
    {
        var list = await db.IntegrationEndpoints.OrderBy(e => e.System).ToListAsync();
        return list.Select(e => new EndpointDto(e.Id, e.Name, e.System, e.Direction, e.Endpoint, e.Protocol,
            e.Frequency, e.Owner, e.IsEnabled, e.UseMock, e.MockFail)).ToList();
    }

    /// <summary>INT-01 新增/更新接口（按 System 唯一）。</summary>
    public async Task<EndpointDto> UpsertAsync(EndpointInput input)
    {
        await EnsurePermissionAsync(UserRole.Admin, UserRole.Dispatcher, UserRole.Finance);
        var e = await db.IntegrationEndpoints.FirstOrDefaultAsync(x => x.System == input.System);
        if (e is null)
        {
            e = new IntegrationEndpoint { System = input.System };
            db.IntegrationEndpoints.Add(e);
        }
        e.Name = input.Name; e.Direction = input.Direction; e.Endpoint = input.Endpoint;
        e.Protocol = input.Protocol; e.Frequency = input.Frequency; e.Owner = input.Owner;
        e.IsEnabled = input.IsEnabled; e.UseMock = input.UseMock; e.MockFail = input.MockFail;
        e.ConfigJson = input.ConfigJson;
        await db.SaveChangesAsync();
        await LogAsync("IntegrationEndpoint", e.Id.ToString(), "Upsert", null, new { input.System, input.IsEnabled, input.UseMock });
        return new EndpointDto(e.Id, e.Name, e.System, e.Direction, e.Endpoint, e.Protocol,
            e.Frequency, e.Owner, e.IsEnabled, e.UseMock, e.MockFail);
    }

    public async Task<EndpointDto> ToggleAsync(Guid id, bool? enabled)
    {
        await EnsurePermissionAsync(UserRole.Admin, UserRole.Dispatcher, UserRole.Finance);
        var e = await db.IntegrationEndpoints.FindAsync(id)
            ?? throw new TmsBusinessException("INT_404", "接口不存在", "请刷新后重试。");
        e.IsEnabled = enabled ?? !e.IsEnabled;
        await db.SaveChangesAsync();
        await LogAsync("IntegrationEndpoint", id.ToString(), "Toggle", null, new { e.IsEnabled });
        return new EndpointDto(e.Id, e.Name, e.System, e.Direction, e.Endpoint, e.Protocol,
            e.Frequency, e.Owner, e.IsEnabled, e.UseMock, e.MockFail);
    }

    /// <summary>INT-05 手动触发同步：Mock 模式返回预设结果；写操作幂等（AC-INT-03）。</summary>
    public async Task<SyncResultDto> SyncAsync(Guid id, string? idempotencyKey, string? body)
    {
        await EnsurePermissionAsync(UserRole.Admin, UserRole.Dispatcher, UserRole.Finance);
        var ep = await db.IntegrationEndpoints.FindAsync(id)
            ?? throw new TmsBusinessException("INT_404", "接口不存在", "请刷新后重试。");
        if (!ep.IsEnabled)
            throw new TmsBusinessException("INT_DISABLED", "接口已停用，无法同步", "请先在接口注册表中启用该接口。");

        var key = idempotencyKey ?? $"sync-{ep.System}-{DateTime.Now:yyyyMMddHHmmss}";
        return await IdempotentAsync($"integration:{ep.System}", key, async () =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // P4：UseMock=false 走真实 HTTP 适配器；Mock 分支保持原有可配置失败语义
            var outcome = ep.UseMock
                ? new CallOutcome(!ep.MockFail,
                    ep.MockFail ? "{\"ok\":false,\"code\":\"MOCK_FAIL\"}" : "{\"ok\":true}",
                    ep.MockFail ? "Mock 失败（用于测试重试链路）" : null)
                : await CallRealEndpointAsync(ep, body);
            var success = outcome.Success;
            var status = success ? IntegrationStatus.Success : IntegrationStatus.Retrying;
            var retry = success ? 0 : 1;
            if (!success && retry >= BackoffMinutes.Length) status = IntegrationStatus.FinalFailed;
            var log = new IntegrationLog
            {
                EndpointId = ep.Id, System = ep.System, Direction = ep.Direction,
                RequestBody = Truncate(body), ResponseBody = Truncate(outcome.Body),
                Status = status, RetryCount = retry, IdempotencyKey = key,
                ErrorMessage = outcome.Error,
                ExecutedTime = DateTime.Now, Creator = UserName
            };
            db.IntegrationLogs.Add(log);
            await db.SaveChangesAsync();
            sw.Stop();
            log.DurationMs = sw.ElapsedMilliseconds;
            await db.SaveChangesAsync();
            await LogAsync("IntegrationLog", log.Id.ToString(), "Sync", null, new { ep.System, status, retry, channel = ep.UseMock ? "Mock" : "HTTP" });
            return new SyncResultDto(success, success ? "同步成功" : "同步失败，已进入重试队列", retry, sw.ElapsedMilliseconds, log.Id,
                Truncate(outcome.Body), outcome.Error);
        });
    }

    /// <summary>P4：真实 HTTP(S) 调用。ConfigJson 支持 method / headers / authHeader / authValue / timeoutMs。</summary>
    private async Task<CallOutcome> CallRealEndpointAsync(IntegrationEndpoint ep, string? body)
    {
        var url = ep.Endpoint?.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return new CallOutcome(false, "{\"ok\":false,\"code\":\"REAL_ENDPOINT_INVALID\"}",
                "真实端点未配置或不是合法 HTTP(S) 地址。");

        var method = "POST";
        var timeoutMs = 5000;
        var headers = new Dictionary<string, string>();
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(ep.ConfigJson) ? "{}" : ep.ConfigJson);
            var cfg = doc.RootElement;
            if (cfg.ValueKind == JsonValueKind.Object)
            {
                if (cfg.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(m.GetString())) method = m.GetString()!;
                if (cfg.TryGetProperty("timeoutMs", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out var v))
                    timeoutMs = Math.Clamp(v, 500, 30000);
                if (cfg.TryGetProperty("headers", out var hs) && hs.ValueKind == JsonValueKind.Object)
                    foreach (var h in hs.EnumerateObject())
                        if (!string.IsNullOrWhiteSpace(h.Name) && h.Value.ValueKind == JsonValueKind.String)
                            headers[h.Name] = h.Value.GetString() ?? "";
                if (cfg.TryGetProperty("authHeader", out var ah) && ah.ValueKind == JsonValueKind.String &&
                    cfg.TryGetProperty("authValue", out var av) && av.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(ah.GetString()))
                    headers[ah.GetString()!] = av.GetString() ?? "";
            }
        }
        catch (JsonException ex)
        {
            return new CallOutcome(false, "{\"ok\":false,\"code\":\"REAL_CONFIG_INVALID\"}", $"接口配置 JSON 无效：{ex.Message}");
        }

        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            using var req = new HttpRequestMessage(new HttpMethod(method), uri);
            if (method is "POST" or "PUT" or "PATCH")
                req.Content = new StringContent(string.IsNullOrWhiteSpace(body) ? "{}" : body, Encoding.UTF8, "application/json");
            foreach (var h in headers) req.Headers.TryAddWithoutValidation(h.Key, h.Value);
            var client = httpFactory.CreateClient("TmsIntegration");
            using var resp = await client.SendAsync(req, cts.Token);
            var text = await resp.Content.ReadAsStringAsync(cts.Token);
            return resp.IsSuccessStatusCode
                ? new CallOutcome(true, string.IsNullOrWhiteSpace(text) ? "{\"ok\":true}" : text, null)
                : new CallOutcome(false, Truncate(text) ?? "{}", $"REAL_ENDPOINT_HTTP_{(int)resp.StatusCode}");
        }
        catch (OperationCanceledException)
        {
            return new CallOutcome(false, "{\"ok\":false,\"code\":\"REAL_ENDPOINT_TIMEOUT\"}", $"真实端点调用超时（{timeoutMs}ms）");
        }
        catch (Exception ex)
        {
            return new CallOutcome(false, "{\"ok\":false,\"code\":\"REAL_ENDPOINT_ERROR\"}", $"真实端点调用失败：{ex.Message}");
        }
    }

    /// <summary>INT-05 失败重试：Retrying → 递增重试次数，达上限转 FinalFailed（AC-INT-04）。</summary>
    public async Task<SyncResultDto> RetryAsync(Guid logId)
    {
        await EnsurePermissionAsync(UserRole.Admin, UserRole.Dispatcher, UserRole.Finance);
        var log = await db.IntegrationLogs.FindAsync(logId)
            ?? throw new TmsBusinessException("INT_404", "同步日志不存在", "请刷新后重试。");
        if (log.Status == IntegrationStatus.Success || log.Status == IntegrationStatus.FinalFailed)
            throw new TmsBusinessException("INT_RETRY_STATE", $"状态 {log.Status} 不可重试", "仅失败且在重试中的记录可手动重试。");
        var ep = await db.IntegrationEndpoints.FindAsync(log.EndpointId)
            ?? throw new TmsBusinessException("INT_404", "关联接口不存在", "请刷新后重试。");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var outcome = ep.UseMock
            ? new CallOutcome(!ep.MockFail,
                ep.MockFail ? "{\"ok\":false,\"code\":\"MOCK_FAIL\"}" : "{\"ok\":true}",
                ep.MockFail ? "Mock 失败（用于测试重试链路）" : null)
            : await CallRealEndpointAsync(ep, log.RequestBody);
        var success = outcome.Success;
        if (success)
        {
            log.Status = IntegrationStatus.Success; log.ResponseBody = Truncate(outcome.Body); log.ErrorMessage = null;
        }
        else
        {
            log.RetryCount++;
            log.Status = log.RetryCount >= BackoffMinutes.Length ? IntegrationStatus.FinalFailed : IntegrationStatus.Retrying;
            log.ErrorMessage = $"第 {log.RetryCount} 次重试失败：{outcome.Error}";
            log.ResponseBody = Truncate(outcome.Body);
        }
        log.ExecutedTime = DateTime.Now;
        await db.SaveChangesAsync();
        sw.Stop(); log.DurationMs = sw.ElapsedMilliseconds;
        await db.SaveChangesAsync();
        await LogAsync("IntegrationLog", log.Id.ToString(), "Retry", null, new { log.Status, log.RetryCount, channel = ep.UseMock ? "Mock" : "HTTP" });
        return new SyncResultDto(success, success ? "重试成功" : $"重试失败（第 {log.RetryCount} 次）", log.RetryCount, sw.ElapsedMilliseconds, log.Id,
            Truncate(outcome.Body), outcome.Error);
    }

    /// <summary>INT-02 同步日志检索。</summary>
    public async Task<List<IntegrationLogDto>> LogsAsync(IntegrationLogQuery q)
    {
        var query = db.IntegrationLogs.AsQueryable();
        if (q.System.HasValue) query = query.Where(l => l.System == q.System.Value);
        if (q.Status.HasValue) query = query.Where(l => l.Status == q.Status.Value);
        var list = await query.OrderByDescending(l => l.ExecutedTime).Take(200).ToListAsync();
        return list.Select(l => new IntegrationLogDto(l.Id, l.EndpointId, l.System, l.Direction,
            Truncate(l.ResponseBody), l.Status, l.DurationMs, l.RetryCount, l.ErrorMessage, l.ExecutedTime)).ToList();
    }

    private static string? Truncate(string? s) => s is null ? null : (s.Length > 2000 ? s[..2000] : s);
}
