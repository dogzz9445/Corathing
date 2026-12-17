using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Links;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 링크한다). 화면: LinkDataTemplates.xaml.

/// <summary>
/// 설정 화면의 장치 포인트 한 줄.
/// </summary>
public partial class DevicePointRowContext : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string? _name;

    [ObservableProperty]
    private LiveValueKind _kind = LiveValueKind.Boolean;

    [ObservableProperty]
    private string? _unit;

    [ObservableProperty]
    private string? _minimum;

    [ObservableProperty]
    private string? _maximum;

    [ObservableProperty]
    private string? _set;

    [ObservableProperty]
    private string? _query;

    [ObservableProperty]
    private string? _read;

    [ObservableProperty]
    private string _onText = "1";

    [ObservableProperty]
    private string _offText = "0";
}

/// <summary>
/// 설정 화면의 장치 포인트 표. 소켓·시리얼·HTTP 장치가 같이 쓴다.
/// 줄을 고치거나 더하고 빼면 <see cref="Changed"/> 가 온다 (<see cref="Load"/> 중에는 오지 않음).
/// </summary>
public partial class DevicePointsEditor : ObservableObject
{
    private bool _loading;

    public IReadOnlyList<LiveValueKind> Kinds { get; } = Enum.GetValues<LiveValueKind>();

    public ObservableCollection<DevicePointRowContext> Rows { get; } = new();

    public event EventHandler? Changed;

    [RelayCommand]
    private void AddPoint()
    {
        var index = Rows.Count + 1;
        while (Rows.Any(r => r.Id == $"point{index}"))
            index++;
        AddRow(new DevicePointRowContext { Id = $"point{index}" });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void RemovePoint(DevicePointRowContext row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Load(IEnumerable<DevicePointDefinition>? points)
    {
        _loading = true;
        try
        {
            foreach (var row in Rows)
                row.PropertyChanged -= OnRowChanged;
            Rows.Clear();
            foreach (var point in points ?? [])
            {
                AddRow(new DevicePointRowContext
                {
                    Id = point.Id,
                    Name = point.Name,
                    Kind = point.Kind,
                    Unit = point.Unit,
                    Minimum = point.Minimum?.ToString(CultureInfo.InvariantCulture),
                    Maximum = point.Maximum?.ToString(CultureInfo.InvariantCulture),
                    Set = point.Set,
                    Query = point.Query,
                    Read = point.Read,
                    OnText = point.OnText,
                    OffText = point.OffText,
                });
            }
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// 표 내용으로 새 정의 목록을 만든다 (기존 정의 객체를 재사용하지 않음: 설정 화면은 복사본을 고친다).
    /// </summary>
    public List<DevicePointDefinition> ToDefinitions() => Rows.Select(row => new DevicePointDefinition
    {
        Id = row.Id.Trim(),
        Name = Blank(row.Name),
        Kind = row.Kind,
        Unit = Blank(row.Unit),
        Minimum = ParseNumber(row.Minimum),
        Maximum = ParseNumber(row.Maximum),
        // 명령 글자는 공백도 의미가 있을 수 있어 자르지 않는다.
        Set = string.IsNullOrEmpty(row.Set) ? null : row.Set,
        Query = string.IsNullOrEmpty(row.Query) ? null : row.Query,
        Read = string.IsNullOrEmpty(row.Read) ? null : row.Read,
        OnText = string.IsNullOrEmpty(row.OnText) ? "1" : row.OnText,
        OffText = string.IsNullOrEmpty(row.OffText) ? "0" : row.OffText,
    }).ToList();

    private void AddRow(DevicePointRowContext row)
    {
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_loading)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static double? ParseNumber(string? text)
        => LinkValues.TryParseNumber(text, out var number) ? number : null;
}
