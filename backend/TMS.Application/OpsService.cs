using Microsoft.EntityFrameworkCore;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>P3 运维接口：存活/就绪探针、部署信息与实体计数，供发布探活与巡检。</summary>
public class OpsService
{
    private readonly TmsDbContext db;
    private readonly MailDeliveryService mail;
    public OpsService(TmsDbContext db, MailDeliveryService mail) { this.db = db; this.mail = mail; }

    public object Live() => new { status = "UP", time = DateTime.Now };

    public async Task<object> ReadyAsync()
    {
        try
        {
            var canConnect = await db.Database.CanConnectAsync();
            return new { status = canConnect ? "READY" : "NOT_READY", database = canConnect, time = DateTime.Now };
        }
        catch (Exception ex)
        {
            return new { status = "NOT_READY", database = false, error = ex.Message, time = DateTime.Now };
        }
    }

    public object Info() => new
    {
        product = "TMS 运输管理系统",
        prd = "V2.0（P2 增补草案）",
        stack = new { backend = "ABP Framework 11 / .NET 11", web = "Vue 3 + Vite + Element Plus", driver = "uni-app（H5）", database = "SQLite", map = "天地图" },
        modules = new[] { "P0 核心闭环", "P1 REP/TRK/INT", "一期增强 DIS-04/TRK-01/02/FIN-02/RPT-05", "P2 绩效/门户/调度/发票", "P3 JWT/路径规划/健康探针", "P4 真实 HTTP/邮件投递/角色校验" },
        build = "demo",
        time = DateTime.Now
    };

    /// <summary>P4：查询本地邮件投递发件箱（File 模式生成 .eml）。</summary>
    public object MailOutbox()
    {
        var dir = mail.Directory;
        var files = System.IO.Directory.Exists(dir)
            ? System.IO.Directory.GetFiles(dir, "*.eml")
                .OrderByDescending(System.IO.File.GetCreationTimeUtc)
                .Take(20).Select(System.IO.Path.GetFileName).ToArray()
            : Array.Empty<string>();
        return new { mode = mail.Mode, directory = dir, count = files.Length, files };
    }

    public async Task<object> MetricsAsync() => new
    {
        users = await db.Users.CountAsync(),
        orders = await db.Orders.CountAsync(),
        waybills = await db.Waybills.CountAsync(),
        exceptions = await db.Exceptions.CountAsync(),
        statements = await db.Statements.CountAsync(),
        invoices = await db.Invoices.CountAsync(),
        operationLogs = await db.OperationLogs.CountAsync(),
        time = DateTime.Now
    };
}
