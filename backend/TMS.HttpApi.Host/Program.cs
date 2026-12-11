using Microsoft.EntityFrameworkCore;
using TMS.EntityFrameworkCore;
using TMS.HttpApi.Host;
using Volo.Abp;

var builder = WebApplication.CreateBuilder(args);

// 本地覆盖优先：appsettings.local.json（不入库） > 环境变量 > appsettings.json
builder.Configuration.AddJsonFile(Path.Combine(builder.Environment.ContentRootPath, "appsettings.local.json"), optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

builder.Services.AddDbContext<TMS.EntityFrameworkCore.TmsDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=tms.db"));

await builder.AddApplicationAsync<TmsHttpApiHostModule>();

var app = builder.Build();
await app.InitializeApplicationAsync();

app.Urls.Add("http://localhost:5000");
await app.RunAsync();
