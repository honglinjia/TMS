using Microsoft.Extensions.DependencyInjection;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace TMS.Application;

[DependsOn(
    typeof(TmsDomainModule),
    typeof(TmsApplicationContractsModule),
    typeof(TmsEntityFrameworkCoreModule))]
public class TmsApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddHttpContextAccessor();
        context.Services.AddHttpClient();
        context.Services.AddScoped<OrderService>();
        context.Services.AddScoped<DispatchService>();
        context.Services.AddScoped<ExecutionService>();
        context.Services.AddScoped<FinanceService>();
        context.Services.AddScoped<MasterDataService>();
        context.Services.AddScoped<MapService>();
        context.Services.AddSingleton<JwtTokenService>();
        context.Services.AddScoped<AuthService>();
        context.Services.AddScoped<ReportService>();
        context.Services.AddScoped<TrackService>();
        context.Services.AddScoped<IntegrationService>();
        context.Services.AddSingleton<MailDeliveryService>();
        context.Services.AddScoped<PhaseOneEnhanceService>();
        context.Services.AddScoped<PerformanceService>();
        context.Services.AddScoped<PortalService>();
        context.Services.AddScoped<SchedulingService>();
        context.Services.AddScoped<FinanceIntegrationService>();
        context.Services.AddScoped<OpsService>();
    }
}
