using TMS.Domain.Shared;
using Volo.Abp.Modularity;

namespace TMS.Domain;

[DependsOn(typeof(TmsDomainSharedModule))]
public class TmsDomainModule : AbpModule { }
