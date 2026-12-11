using TMS.Domain;
using Volo.Abp.Modularity;

namespace TMS.EntityFrameworkCore;

[DependsOn(typeof(TmsDomainModule))]
public class TmsEntityFrameworkCoreModule : AbpModule { }
