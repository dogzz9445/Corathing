using Corathing.Contracts.Attributes;

namespace Corathing.Widgets.Basics.DataSources.Obs;

/// <summary>
/// 음소거를 포인트로 내놓을 OBS 오디오 입력. 포인트 값은 음소거됐으면 true.
/// </summary>
public class ObsAudioInput
{
    /// <summary>
    /// 포인트 id. 예: "mic".
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// OBS 의 입력(소스) 이름. 예: "Mic/Aux".
    /// </summary>
    public string Input { get; set; } = "";
}

public class ObsDataSourceOption
{
    public const int MinimumPort = 1;
    public const int MaximumPort = 65_535;

    /// <summary>
    /// OBS 가 도는 PC. 같은 PC 면 127.0.0.1.
    /// </summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>
    /// OBS > 도구 > WebSocket 서버 설정의 포트 (기본 4455).
    /// </summary>
    public int Port { get; set; } = 4455;

    /// <summary>
    /// WebSocket 서버 비밀번호. 인증을 끈 OBS 면 비워 둔다.
    /// 비밀 값이라 상태 파일에는 암호화해서 쓰고, 매니페스트로 내보낼 때는 빠진다 (<see cref="CoraSecretAttribute"/>).
    /// </summary>
    [CoraSecret]
    public string? Password { get; set; }

    /// <summary>
    /// 연결이 끊기면 이 시간 뒤 다시 연결 (구독하는 위젯이 있을 때만). 0 이면 다시 연결하지 않음.
    /// </summary>
    public int ReconnectSeconds { get; set; } = 5;

    public int ConnectTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// 방송·녹화 시간(streamTime, recordTime)을 묻는 주기. 0 이면 묻지 않음 (상태 변화는 이벤트로 온다).
    /// </summary>
    public int PollSeconds { get; set; } = 1;

    /// <summary>
    /// 음소거를 포인트로 내놓을 오디오 입력들.
    /// </summary>
    public List<ObsAudioInput> AudioInputs { get; set; } = new();

    public int HistoryLength { get; set; } = 50;
}
