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

    /// <summary>
    /// 드라이브 포인트 id 의 앞부분. "C:\" → "disk.C", 마운트 폴더는 글자·숫자만 남긴다.
    /// </summary>
    public static string DrivePointId(string driveName)
    {
        var normalized = NormalizeDriveName(driveName) ?? driveName;
        if (normalized.Length == 3 && normalized[1] == ':')
            return "disk." + normalized[0];
        var cleaned = new string(normalized.Where(char.IsLetterOrDigit).ToArray());
        return "disk." + (cleaned.Length == 0 ? "unknown" : cleaned);
    }
}
