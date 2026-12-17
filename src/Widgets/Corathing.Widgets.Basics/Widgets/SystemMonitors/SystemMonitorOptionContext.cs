using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Widgets.Basics.DataSources.SystemMetrics;

namespace Corathing.Widgets.Basics.Widgets.SystemMonitors;

public partial class SystemMonitorOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private bool _showCpu;

    [ObservableProperty]
    private bool _showMemory;

    [ObservableProperty]
    private bool _showDisk;

    [ObservableProperty]
    private bool _showNetwork;

    [ObservableProperty]
    private bool _showGraph;

    [ObservableProperty]
    private string? _drive;

    [ObservableProperty]
    private SystemMetricsDataSourceSelector? _dataSourceSelector;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not SystemMonitorOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SystemMonitorOption)}");

        DataSourceSelector = new SystemMetricsDataSourceSelector(Services!);
        DataSourceSelector.PropertyChanged += (_, _) =>
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(DataSourceSelector)));
        CustomSettings = option;
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not SystemMonitorOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SystemMonitorOption)}");

        option.ShowCpu = ShowCpu;
        option.ShowMemory = ShowMemory;
        option.ShowDisk = ShowDisk;
        option.ShowNetwork = ShowNetwork;
        option.ShowGraph = ShowGraph;
        option.Drive = string.IsNullOrWhiteSpace(Drive) ? null : Drive.Trim();
        if (DataSourceSelector?.SelectedDataSourceContext != null)
            option.SystemMetricsDataSourceId = DataSourceSelector.SelectedDataSourceContext.DataSourceId;
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not SystemMonitorOption systemMonitorOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SystemMonitorOption)}");

        ShowCpu = systemMonitorOption.ShowCpu;
        ShowMemory = systemMonitorOption.ShowMemory;
        ShowDisk = systemMonitorOption.ShowDisk;
        ShowNetwork = systemMonitorOption.ShowNetwork;
        ShowGraph = systemMonitorOption.ShowGraph;
        Drive = systemMonitorOption.Drive;
        DataSourceSelector?.Select(systemMonitorOption.SystemMetricsDataSourceId);
    }
}
