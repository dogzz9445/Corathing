using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Links;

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
/// 소켓·시리얼 설정 화면의 공통 부분. 상위 설정 컨텍스트가 <see cref="Changed"/> 를 받아 저장한다.
/// </summary>
public partial class LinkSettingsContext : ObservableObject
{
    public IReadOnlyList<LinkPayloadFormat> Formats { get; } = Enum.GetValues<LinkPayloadFormat>();

    public IReadOnlyList<LinkLineEnding> LineEndings { get; } = Enum.GetValues<LinkLineEnding>();

    public IReadOnlyList<LiveValueKind> Kinds { get; } = Enum.GetValues<LiveValueKind>();

    public ObservableCollection<DevicePointRowContext> Rows { get; } = new();

    [ObservableProperty]
    private LinkPayloadFormat _format;

    [ObservableProperty]
    private LinkLineEnding _lineEnding;

    [ObservableProperty]
    private bool _autoConnect;

    [ObservableProperty]
    private int _reconnectSeconds;

    [ObservableProperty]
    private int _pollSeconds;

    /// <summary>
    /// 장치 포인트 정의의 문제 (id 형식, 중복, 정규식 오류). 저장할 때마다 다시 계산한다.
    /// </summary>
    [ObservableProperty]
    private string? _problems;

    private bool _loading;

    public event EventHandler? Changed;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName != nameof(Problems))
            Changed?.Invoke(this, EventArgs.Empty);
    }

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

    public void Load(LinkDataSourceOption option)
    {
        _loading = true;
        try
        {
            Format = option.Format;
            LineEnding = option.LineEnding;
            AutoConnect = option.AutoConnect;
            ReconnectSeconds = option.ReconnectSeconds;
            PollSeconds = option.PollSeconds;

            foreach (var row in Rows)
                row.PropertyChanged -= OnRowChanged;
            Rows.Clear();
            foreach (var point in option.Points ?? [])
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

    public void Apply(LinkDataSourceOption option)
    {
        option.Format = Format;
        option.LineEnding = LineEnding;
        option.AutoConnect = AutoConnect;
        option.ReconnectSeconds = Math.Clamp(ReconnectSeconds, 0, 3_600);
        option.PollSeconds = Math.Clamp(PollSeconds, 0, 3_600);
        // 기존 정의 객체를 재사용하지 않고 새로 만든다 (설정 화면은 복사본을 고친다).
        option.Points = Rows.Select(row => new DevicePointDefinition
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

        var map = new DevicePointMap(option.Points, LinkPoints.Reserved);
        if (option.Format != LinkPayloadFormat.Text && option.Points.Count > 0)
            map.Problems.Add("device points need the Text format");
        Problems = map.Problems.Count == 0 ? null : string.Join(Environment.NewLine, map.Problems);
    }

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
