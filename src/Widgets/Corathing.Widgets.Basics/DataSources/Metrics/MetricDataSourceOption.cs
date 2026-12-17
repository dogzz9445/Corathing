namespace Corathing.Widgets.Basics.DataSources.Metrics;

public enum MetricSourceKind
{
    /// <summary>URL 에 GET 요청.</summary>
    Http,

    /// <summary>프로그램을 실행해 표준 출력을 읽음.</summary>
    Command,
}

public class MetricDataSourceOption
{
    public const int MinimumIntervalSeconds = 1;
    public const int MaximumIntervalSeconds = 86_400;
    public const int MinimumTimeoutSeconds = 1;
    public const int MaximumTimeoutSeconds = 300;

    public MetricSourceKind Kind { get; set; } = MetricSourceKind.Http;

    /// <summary>
    /// Kind 가 Http 일 때 GET 할 주소.
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// Kind 가 Command 일 때 실행할 프로그램 (예: "powershell", "python").
    /// </summary>
    public string? Command { get; set; }

    /// <summary>
    /// Command 에 넘길 인자 한 줄.
    /// </summary>
    public string? Arguments { get; set; }

    /// <summary>
    /// 출력(JSON)에서 값을 뽑을 경로. 예: "data.items[0].value". 비우면 출력 전체.
    /// </summary>
    public string? ValuePath { get; set; }

    /// <summary>
    /// 값의 단위. "%", "B", "B/s", "ms" 는 표시할 때 줄여 쓰고, 그 외는 뒤에 붙인다.
    /// </summary>
    public string? Unit { get; set; }

    /// <summary>
    /// 표시 범위 힌트 (게이지·그래프).
    /// </summary>
    public double? Minimum { get; set; }

    public double? Maximum { get; set; }

    /// <summary>
    /// 갱신 간격 (초, 1~86400).
    /// </summary>
    public int IntervalSeconds { get; set; } = 30;

    /// <summary>
    /// 요청/실행 제한 시간 (초, 1~300).
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// 그래프에 남길 개수.
    /// </summary>
    public int HistoryLength { get; set; } = 60;
}
