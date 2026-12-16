using Corathing.Contracts.DataContexts;
using Corathing.Widgets.Basics.DataSources.Metrics;

namespace Corathing.Widgets.Basics.DataSources.Lives;

/// <summary>
/// 종류와 상관없이 실시간 데이터소스(<see cref="LiveDataSourceContext"/>)를 고른다.
/// 아무것도 고르지 않았을 때 설정 버튼은 지표 데이터소스 관리 화면을 연다 (새로 만들 수 있게).
/// </summary>
public class LiveDataSourceSelector : DataSourceSelector<LiveDataSourceContext>
{
    public LiveDataSourceSelector(IServiceProvider services, Guid? guid = null) :
        base(services: services, guid: guid)
    {
        HintSelectionText = "Data source";
    }

    protected override Type? GetSettingsDataSourceType()
        => SelectedDataSourceContext?.GetType() ?? typeof(MetricDataSourceContext);
}
