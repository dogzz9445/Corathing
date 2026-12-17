using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

public class SystemMetricsDataSourceSelector : DataSourceSelector<SystemMetricsDataSourceContext>
{
    public SystemMetricsDataSourceSelector(IServiceProvider services, Guid? guid = null) :
        base(
        services: services,
        guid: guid,
        selectDefaultCreateIfEmpty: true
        )
    {
    }
}
