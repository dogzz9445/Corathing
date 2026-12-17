namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

public class SystemMetricsDataSourceOption
{
    public const int MinimumSampleIntervalMs = 250;
    public const int MaximumSampleIntervalMs = 60_000;
    public const int MinimumHistoryLength = 2;
    public const int MaximumHistoryLength = 3_600;

    /// <summary>
    /// 측정 간격 (밀리초, 250~60000).
    /// </summary>
    public int SampleIntervalMs { get; set; } = 1000;

    /// <summary>
    /// 그래프에 남길 측정 개수 (2~3600).
    /// </summary>
    public int HistoryLength { get; set; } = 60;
}
