using Corathing.Contracts.Attributes;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.HttpDevices;

public class HttpDeviceDataSourceOption
{
    public const int MaximumPollSeconds = 86_400;
    public const int MinimumTimeoutSeconds = 1;
    public const int MaximumTimeoutSeconds = 120;

    /// <summary>
    /// 장치 주소. 예: "http://192.168.0.50". 요청 줄이 절대 URL 이면 쓰지 않는다. 스킴을 빼면 http.
    /// </summary>
    public string? BaseUrl { get; set; }

    /// <summary>
    /// 모든 요청에 붙일 헤더. 예: Authorization: "Bearer …" (Home Assistant 장기 토큰).
    /// 토큰이 들어가므로 값 전체를 비밀 값으로 다룬다: 상태 파일에는 암호화해서 쓰고,
    /// 매니페스트로 내보낼 때는 헤더 전체가 빠진다 (<see cref="CoraSecretAttribute"/>).
    /// </summary>
    [CoraSecret]
    public Dictionary<string, string>? Headers { get; set; }

    /// <summary>
    /// 장치 포인트. set·query 는 요청 줄 (<see cref="HttpDeviceRequest"/>), read 는 응답 본문에서 값을 찾는 정규식.
    /// </summary>
    public List<DevicePointDefinition> Points { get; set; } = new();

    /// <summary>
    /// 구독하는 위젯이 있는 동안 query 를 이 주기로 보낸다. 0 이면 처음 한 번과 set 직후에만.
    /// </summary>
    public int PollSeconds { get; set; } = 10;

    public int TimeoutSeconds { get; set; } = 5;

    public int HistoryLength { get; set; } = 50;
}
