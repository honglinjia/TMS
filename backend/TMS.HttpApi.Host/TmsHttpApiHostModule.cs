using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TMS.EntityFrameworkCore;
using TMS.Application;
using TMS.HttpApi.Controllers;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace TMS.HttpApi.Host;

[DependsOn(
    typeof(AbpAspNetCoreMvcModule),
    typeof(TmsHttpApiModule),
    typeof(TmsEntityFrameworkCoreModule))]
public class TmsHttpApiHostModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddCors(options => options.AddPolicy("tms", policy =>
            policy.WithOrigins("http://localhost:5173", "http://localhost:8080", "http://localhost:5174")
                  .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

        context.Services.AddControllers()
            .AddApplicationPart(typeof(TmsControllerBase).Assembly)
            .AddJsonOptions(o =>
            {
                o.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                o.JsonSerializerOptions.DictionaryKeyPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });
        context.Services.AddTransient<ExceptionMiddleware>();
    }

    public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        app.UseCors("tms");
        app.UseMiddleware<ExceptionMiddleware>();
        app.UseRouting();
        app.UseConfiguredEndpoints();

        using var scope = context.ServiceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TmsDbContext>();
        await DbInitializer.SeedAsync(db);

        _ = Task.Run(async () =>
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromMinutes(5));
                try
                {
                    using var s = context.ServiceProvider.CreateScope();
                    await s.ServiceProvider.GetRequiredService<ExecutionService>().EscalateTimeoutsAsync();
                    await s.ServiceProvider.GetRequiredService<ExecutionService>().CheckArrivalWarningsAsync();
                }
                catch { /* 后台兜底失败不影响主链路 */ }
            }
        });
    }
}
