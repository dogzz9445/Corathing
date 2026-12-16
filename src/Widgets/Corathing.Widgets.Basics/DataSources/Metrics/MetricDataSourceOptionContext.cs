using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.DataSources.Metrics;

public partial class MetricDataSourceOptionContext : CustomSettingsContext
{
    public IReadOnlyList<MetricSourceKind> Kinds { get; } = Enum.GetValues<MetricSourceKind>();

    [ObservableProperty]
    private MetricSourceKind _kind;

    [ObservableProperty]
    private string? _url;

    [ObservableProperty]
    private string? _command;

    [ObservableProperty]
    private string? _arguments;

    [ObservableProperty]
    private string? _valuePath;

    [ObservableProperty]
    private string? _unit;

    // 빈 칸을 허용하려고 글자로 받는다.
    [ObservableProperty]
    private string? _minimum;

    [ObservableProperty]
    private string? _maximum;

    [ObservableProperty]
    private int _intervalSeconds;

    [ObservableProperty]
    private int _timeoutSeconds;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not MetricDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(MetricDataSourceOption)}");
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not MetricDataSourceOption option)
            return;
        option.Kind = Kind;
        option.Url = Blank(Url);
        option.Command = Blank(Command);
        option.Arguments = Blank(Arguments);
        option.ValuePath = Blank(ValuePath);
        option.Unit = Blank(Unit);
        option.Minimum = ParseNumber(Minimum);
        option.Maximum = ParseNumber(Maximum);
        option.IntervalSeconds = Math.Clamp(IntervalSeconds,
            MetricDataSourceOption.MinimumIntervalSeconds, MetricDataSourceOption.MaximumIntervalSeconds);
        option.TimeoutSeconds = Math.Clamp(TimeoutSeconds,
            MetricDataSourceOption.MinimumTimeoutSeconds, MetricDataSourceOption.MaximumTimeoutSeconds);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not MetricDataSourceOption metricOption)
            return;
        Kind = metricOption.Kind;
        Url = metricOption.Url;
        Command = metricOption.Command;
        Arguments = metricOption.Arguments;
        ValuePath = metricOption.ValuePath;
        Unit = metricOption.Unit;
        Minimum = metricOption.Minimum?.ToString(CultureInfo.InvariantCulture);
        Maximum = metricOption.Maximum?.ToString(CultureInfo.InvariantCulture);
        IntervalSeconds = metricOption.IntervalSeconds;
        TimeoutSeconds = metricOption.TimeoutSeconds;
    }

    internal static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    internal static double? ParseNumber(string? text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}
