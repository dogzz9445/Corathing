using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.HttpDevices;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 링크한다). 화면: HttpDeviceDataSourceDataTemplates.xaml.

public partial class HttpDeviceDataSourceOptionContext : CustomSettingsContext
{
    /// <summary>
    /// 장치 포인트 표 (소켓·시리얼과 같은 편집기).
    /// </summary>
    public DevicePointsEditor Points { get; } = new();

    [ObservableProperty]
    private string? _baseUrl;

    /// <summary>
    /// "이름: 값" 한 줄에 하나.
    /// </summary>
    [ObservableProperty]
    private string? _headers;

    [ObservableProperty]
    private int _pollSeconds;

    [ObservableProperty]
    private int _timeoutSeconds;

    /// <summary>
    /// 헤더·장치 포인트 정의의 문제. 저장할 때마다 다시 계산한다.
    /// </summary>
    [ObservableProperty]
    private string? _problems;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not HttpDeviceDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(HttpDeviceDataSourceOption)}");
        Points.Changed += (_, _) => OnPropertyChanged(new PropertyChangedEventArgs(nameof(Points)));
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not HttpDeviceDataSourceOption option)
            return;
        var problems = new List<string>();
        option.BaseUrl = string.IsNullOrWhiteSpace(BaseUrl) ? null : BaseUrl.Trim();
        var headers = HttpDeviceRequest.ParseHeaderLines(Headers, problems);
        option.Headers = headers.Count == 0 ? null : headers;
        option.PollSeconds = Math.Clamp(PollSeconds, 0, HttpDeviceDataSourceOption.MaximumPollSeconds);
        option.TimeoutSeconds = Math.Clamp(TimeoutSeconds,
            HttpDeviceDataSourceOption.MinimumTimeoutSeconds, HttpDeviceDataSourceOption.MaximumTimeoutSeconds);
        option.Points = Points.ToDefinitions();

        var map = new DevicePointMap(option.Points, HttpDevicePoints.Reserved);
        problems.AddRange(map.Problems);
        foreach (var definition in map.Definitions)
        {
            if (!string.IsNullOrEmpty(definition.Set) && !HttpDeviceRequest.TryParse(definition.Set, out _, out var error))
                problems.Add($"point '{definition.Id}': set {error}");
        }
        Problems = problems.Count == 0 ? null : string.Join(Environment.NewLine, problems);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not HttpDeviceDataSourceOption httpOption)
            return;
        BaseUrl = httpOption.BaseUrl;
        Headers = HttpDeviceRequest.FormatHeaderLines(httpOption.Headers);
        PollSeconds = httpOption.PollSeconds;
        TimeoutSeconds = httpOption.TimeoutSeconds;
        Points.Load(httpOption.Points);
    }
}
