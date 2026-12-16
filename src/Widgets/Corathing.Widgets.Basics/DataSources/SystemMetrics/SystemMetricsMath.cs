using System.Globalization;

namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

/// <summary>
/// 누적 CPU 시간 (100ns 단위). Windows GetSystemTimes 와 같이 kernel 에 idle 이 포함된다.
/// </summary>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);

public static class SystemMetricsMath
{
    /// <summary>
    /// 두 시점의 누적 CPU 시간으로 사용률(0~100)을 구한다. 구간이 0 이거나 값이 거꾸로 가면 NaN.
    /// </summary>
    public static double CpuPercent(CpuTimes previous, CpuTimes current)
    {
        if (current.Idle < previous.Idle || current.Kernel < previous.Kernel || current.User < previous.User)
            return double.NaN;

        var idle = current.Idle - previous.Idle;
        var total = (current.Kernel - previous.Kernel) + (current.User - previous.User);
        if (total == 0)
            return double.NaN;

        var busy = total > idle ? total - idle : 0;
        return Math.Clamp(busy * 100.0 / total, 0, 100);
    }

    /// <summary>
    /// 누적 바이트 수 두 개로 초당 속도를 구한다. 어댑터가 바뀌어 누적값이 줄면 0.
    /// </summary>
    public static double Rate(long previousBytes, long currentBytes, TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero)
            return double.NaN;
        var delta = currentBytes - previousBytes;
        return delta <= 0 ? 0 : delta / elapsed.TotalSeconds;
    }

    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    /// <summary>
    /// 1024 단위로 줄여 쓴다. 예: 1536 → "1.5 KB", 3.2e9 → "3.0 GB".
    /// </summary>
    public static string FormatBytes(double bytes)
    {
        if (double.IsNaN(bytes))
            return "-";
        var unit = 0;
        var value = Math.Max(0, bytes);
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        var format = unit == 0 || value >= 100 ? "0" : "0.0";
        return value.ToString(format, CultureInfo.InvariantCulture) + " " + Units[unit];
    }

    public static string FormatRate(double bytesPerSecond)
        => double.IsNaN(bytesPerSecond) ? "-" : FormatBytes(bytesPerSecond) + "/s";

    public static string FormatPercent(double percent)
        => double.IsNaN(percent) ? "-" : Math.Round(percent).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>
    /// "c", "C:", "C:\" → "C:\". 비어 있으면 null. 드라이브 문자가 아닌 경로(마운트 폴더)는 끝에 \ 만 맞춘다.
    /// </summary>
    public static string? NormalizeDriveName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var trimmed = name.Trim();
        if (trimmed.Length == 1 && char.IsLetter(trimmed[0]))
            return char.ToUpperInvariant(trimmed[0]) + @":\";
        if (trimmed.Length == 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
            return char.ToUpperInvariant(trimmed[0]) + @":\";
        if (trimmed.Length >= 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
            trimmed = char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
        return trimmed.EndsWith('\\') ? trimmed : trimmed + "\\";
    }
}

/// <summary>
/// 최근 N개 값을 담는 고리 버퍼. UI 스레드에서만 쓴다 (잠금 없음).
/// </summary>
public sealed class MetricHistory
{
    private double[] _buffer;
    private int _start;

    public MetricHistory(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _buffer = new double[capacity];
    }

    public int Capacity => _buffer.Length;

    public int Count { get; private set; }

    public void Add(double value)
    {
        if (Count < _buffer.Length)
        {
            _buffer[(_start + Count) % _buffer.Length] = value;
            Count++;
        }
        else
        {
            _buffer[_start] = value;
            _start = (_start + 1) % _buffer.Length;
        }
    }

    /// <summary>
    /// 오래된 값부터 최신 값 순서로 복사한다.
    /// </summary>
    public double[] ToArray()
    {
        var result = new double[Count];
        for (var i = 0; i < Count; i++)
            result[i] = _buffer[(_start + i) % _buffer.Length];
        return result;
    }

    /// <summary>
    /// 용량을 바꾼다. 줄어들면 최신 값만 남긴다.
    /// </summary>
    public void Resize(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        if (capacity == _buffer.Length)
            return;
        var values = ToArray();
        _buffer = new double[capacity];
        _start = 0;
        Count = 0;
        foreach (var value in values.Skip(Math.Max(0, values.Length - capacity)))
            Add(value);
    }

    public void Clear()
    {
        _start = 0;
        Count = 0;
    }
}
