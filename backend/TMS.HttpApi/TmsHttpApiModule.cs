using TMS.Application;
using TMS.Application.Contracts;
using Volo.Abp.Modularity;

namespace TMS.HttpApi;

[DependsOn(typeof(TmsApplicationContractsModule), typeof(TmsApplicationModule))]
public class TmsHttpApiModule : AbpModule { }
