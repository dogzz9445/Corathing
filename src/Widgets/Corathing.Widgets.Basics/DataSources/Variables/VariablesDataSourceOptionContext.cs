using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Variables;

/// <summary>
/// 설정 화면의 변수 한 줄.
/// </summary>
public partial class VariableRowContext : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string? _name;

    [ObservableProperty]
    private LiveValueKind _kind = LiveValueKind.Boolean;

    /// <summary>
    /// 값을 글자로 (true, 21.5, text). 저장할 때 종류에 맞게 해석한다.
    /// </summary>
    [ObservableProperty]
    private string? _valueText;

    [ObservableProperty]
    private string? _unit;

    [ObservableProperty]
    private string? _minimum;

    [ObservableProperty]
    private string? _maximum;

    /// <summary>
    /// 값을 해석하지 못했을 때의 이유. 비어 있으면 문제없음.
    /// </summary>
    [ObservableProperty]
    private string? _error;
}

public partial class VariablesDataSourceOptionContext : CustomSettingsContext
{
    public IReadOnlyList<LiveValueKind> Kinds { get; } = Enum.GetValues<LiveValueKind>();

    public ObservableCollection<VariableRowContext> Rows { get; } = new();

    [ObservableProperty]
    private string? _problems;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not VariablesDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(VariablesDataSourceOption)}");
    }

    [RelayCommand]
    private void AddVariable()
    {
        var index = Rows.Count + 1;
        while (Rows.Any(r => r.Id == $"var{index}"))
            index++;
        AddRow(new VariableRowContext { Id = $"var{index}", ValueText = "false" });
        RowsChanged();
    }

    [RelayCommand]
    private void RemoveVariable(VariableRowContext row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        RowsChanged();
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not VariablesDataSourceOption option)
            return;

        // 기존 정의 객체를 재사용하지 않고 새로 만든다 (설정 화면은 복사본을 고친다).
        var definitions = new List<VariableDefinition>();
        foreach (var row in Rows)
        {
            var definition = new VariableDefinition
            {
                Id = row.Id.Trim(),
                Name = Blank(row.Name),
                Kind = row.Kind,
                Unit = Blank(row.Unit),
                Minimum = ParseNumber(row.Minimum),
                Maximum = ParseNumber(row.Maximum),
            };
            if (string.IsNullOrWhiteSpace(row.ValueText))
            {
                row.Error = null;
            }
            else if (VariableValues.TryParse(definition, row.ValueText, out var value, out var error))
            {
                definition.Value = value;
                row.Error = null;
            }
            else
            {
                row.Error = error;
            }
            definitions.Add(definition);
        }
        option.Variables = definitions;

        var problems = new List<string>();
        VariableValues.Valid(definitions, problems);
        Problems = problems.Count == 0 ? null : string.Join(Environment.NewLine, problems);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not VariablesDataSourceOption variablesOption)
            return;

        foreach (var row in Rows)
            row.PropertyChanged -= OnRowChanged;
        Rows.Clear();
        foreach (var definition in variablesOption.Variables ?? [])
        {
            AddRow(new VariableRowContext
            {
                Id = definition.Id,
                Name = definition.Name,
                Kind = definition.Kind,
                ValueText = ToText(definition.Value),
                Unit = definition.Unit,
                Minimum = definition.Minimum?.ToString(CultureInfo.InvariantCulture),
                Maximum = definition.Maximum?.ToString(CultureInfo.InvariantCulture),
            });
        }
    }

    private void AddRow(VariableRowContext row)
    {
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Error 는 저장 과정에서 바뀌는 표시용이라 다시 저장하지 않는다.
        if (e.PropertyName != nameof(VariableRowContext.Error))
            RowsChanged();
    }

    // 줄이 바뀐 것을 기반 클래스의 PropertyChanged 로 알려야 저장(OnContextChanged)이 돈다.
    private void RowsChanged() => OnPropertyChanged(new PropertyChangedEventArgs(nameof(Rows)));

    private static string? ToText(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node?.ToJsonString();

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static double? ParseNumber(string? text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}
