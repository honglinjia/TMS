using TMS.Domain.Shared;
using Volo.Abp.Modularity;

namespace TMS.Application.Contracts;

[DependsOn(typeof(TmsDomainSharedModule))]
public class TmsApplicationContractsModule : AbpModule { }
