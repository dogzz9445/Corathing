using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

namespace Corathing.Widgets.Basics.DataSources.Links;

/// <summary>
/// 소켓·시리얼 설정 화면의 공통 부분. 상위 설정 컨텍스트가 <see cref="Changed"/> 를 받아 저장한다.
/// </summary>
public partial class LinkSettingsContext : ObservableObject
{
    public IReadOnlyList<LinkPayloadFormat> Formats { get; } = Enum.GetValues<LinkPayloadFormat>();

    public IReadOnlyList<LinkLineEnding> LineEndings { get; } = Enum.GetValues<LinkLineEnding>();

    /// <summary>
    /// 장치 포인트 표 (HTTP 장치와 같은 편집기).
    /// </summary>
    public DevicePointsEditor Points { get; } = new();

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

    public LinkSettingsContext()
    {
        Points.Changed += (_, _) =>
        {
            if (!_loading)
                Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName != nameof(Problems))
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

            Points.Load(option.Points);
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
        option.Points = Points.ToDefinitions();

        var map = new DevicePointMap(option.Points, LinkPoints.Reserved);
        if (option.Format != LinkPayloadFormat.Text && option.Points.Count > 0)
            map.Problems.Add("device points need the Text format");
        Problems = map.Problems.Count == 0 ? null : string.Join(Environment.NewLine, map.Problems);
    }
}
