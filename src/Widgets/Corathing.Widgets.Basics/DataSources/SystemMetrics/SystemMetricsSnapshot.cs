namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

// 이 파일과 SystemMetricsMath.cs 는 Windows/WPF 에 의존하지 않는다 (계산만 따로 검증할 수 있게).

/// <summary>
/// 드라이브 하나의 용량.
/// </summary>
public sealed record DriveUsage(string Name, long TotalBytes, long FreeBytes)
{
    public long UsedBytes => TotalBytes - FreeBytes;

    public double UsedPercent => TotalBytes > 0 ? UsedBytes * 100.0 / TotalBytes : 0;
}

/// <summary>
/// 한 번 측정한 시스템 지표. 측정할 수 없었던 값은 <see cref="double.NaN"/>.
/// </summary>
public sealed record SystemMetricsSnapshot(
    DateTime Time,
    double CpuPercent,
    double MemoryPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    double NetworkReceiveBytesPerSecond,
    double NetworkSendBytesPerSecond,
    IReadOnlyList<DriveUsage> Drives);
