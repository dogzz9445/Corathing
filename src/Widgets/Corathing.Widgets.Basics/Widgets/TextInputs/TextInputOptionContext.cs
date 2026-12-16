using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Widgets.Basics.DataSources.Lives;

namespace Corathing.Widgets.Basics.Widgets.TextInputs;

public partial class TextInputOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private LiveDataSourceSelector? _dataSourceSelector;

    [ObservableProperty]
    private string? _action;

    [ObservableProperty]
    private string? _point;

    [ObservableProperty]
    private string? _label;

    /// <summary>
    /// 쉼표로 나눈 포인트 id.
    /// </summary>
    [ObservableProperty]
    private string? _logPoints;

    [ObservableProperty]
    private bool _showLog;

    [ObservableProperty]
    private string? _maxLines;

    [ObservableProperty]
    private bool _clearAfterSend;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not TextInputOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(TextInputOption)}");

        DataSourceSelector = new LiveDataSourceSelector(Services!);
        DataSourceSelector.PropertyChanged += (_, _) => OnPropertyChanged(new PropertyChangedEventArgs(nameof(DataSourceSelector)));
        CustomSettings = option;
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not TextInputOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(TextInputOption)}");

        option.DataSourceId = DataSourceSelector?.SelectedDataSourceContext?.DataSourceId;
        option.Action = Blank(Action);
        option.Point = Blank(Point);
        option.Label = Blank(Label);
        option.LogPoints = (LogPoints ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        option.ShowLog = ShowLog;
        option.MaxLines = int.TryParse(MaxLines, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lines)
            ? Math.Clamp(lines, 10, 5_000) : 200;
        option.ClearAfterSend = ClearAfterSend;
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not TextInputOption inputOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(TextInputOption)}");

        DataSourceSelector?.Select(inputOption.DataSourceId);
        Action = inputOption.Action;
        Point = inputOption.Point;
        Label = inputOption.Label;
        LogPoints = string.Join(", ", inputOption.LogPoints ?? []);
        ShowLog = inputOption.ShowLog;
        MaxLines = inputOption.MaxLines.ToString(CultureInfo.InvariantCulture);
        ClearAfterSend = inputOption.ClearAfterSend;
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
