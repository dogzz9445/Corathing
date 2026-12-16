using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

public partial class SystemMetricsDataSourceOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private int _sampleIntervalMs;

    [ObservableProperty]
    private int _historyLength;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not SystemMetricsDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SystemMetricsDataSourceOption)}");
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not SystemMetricsDataSourceOption option)
            return;
        option.SampleIntervalMs = Math.Clamp(SampleIntervalMs,
            SystemMetricsDataSourceOption.MinimumSampleIntervalMs, SystemMetricsDataSourceOption.MaximumSampleIntervalMs);
        option.HistoryLength = Math.Clamp(HistoryLength,
            SystemMetricsDataSourceOption.MinimumHistoryLength, SystemMetricsDataSourceOption.MaximumHistoryLength);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not SystemMetricsDataSourceOption systemMetricsOption)
            return;
        SampleIntervalMs = systemMetricsOption.SampleIntervalMs;
        HistoryLength = systemMetricsOption.HistoryLength;
    }
}
