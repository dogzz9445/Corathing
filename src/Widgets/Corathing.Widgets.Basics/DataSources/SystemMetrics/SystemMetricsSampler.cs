using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

/// <summary>
/// Windows API 로 시스템 지표를 잰다. 추가 패키지나 관리자 권한이 필요 없는 값만 다룬다
/// (CPU 사용률, 메모리, 고정 드라이브 용량, 네트워크 송수신 속도). 온도·GPU 는 다루지 않는다.
/// <para>
/// CPU 와 네트워크는 직전 측정과의 차이로 구하므로 <see cref="Prime"/> 다음 <see cref="Sample"/> 부터 값이 나온다.
/// </para>
/// </summary>
public sealed class SystemMetricsSampler
{
    private CpuTimes? _previousCpu;
    private long _previousReceived;
    private long _previousSent;
    private long _previousTimestamp;
    private bool _hasPreviousNetwork;

    public static string? SystemDriveName =>
        Path.GetPathRoot(Environment.SystemDirectory);

    /// <summary>
    /// 기준값만 잡는다. 시작 직후 첫 측정이 의미 있는 값이 되도록 먼저 부른다.
    /// </summary>
    public void Prime()
    {
        _previousCpu = ReadCpuTimes();
        _hasPreviousNetwork = TryReadNetworkBytes(out _previousReceived, out _previousSent);
        _previousTimestamp = Stopwatch.GetTimestamp();
    }

    public SystemMetricsSnapshot Sample()
    {
        var now = DateTime.Now;
        var timestamp = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(_previousTimestamp, timestamp);

        var cpu = double.NaN;
        var currentCpu = ReadCpuTimes();
        if (currentCpu != null && _previousCpu != null)
            cpu = SystemMetricsMath.CpuPercent(_previousCpu.Value, currentCpu.Value);
        _previousCpu = currentCpu;

        double receiveRate = double.NaN, sendRate = double.NaN;
        if (TryReadNetworkBytes(out var received, out var sent))
        {
            if (_hasPreviousNetwork)
            {
                receiveRate = SystemMetricsMath.Rate(_previousReceived, received, elapsed);
                sendRate = SystemMetricsMath.Rate(_previousSent, sent, elapsed);
            }
            _previousReceived = received;
            _previousSent = sent;
            _hasPreviousNetwork = true;
        }
        _previousTimestamp = timestamp;

        double memoryPercent = double.NaN;
        long memoryUsed = 0, memoryTotal = 0;
        if (TryReadMemory(out var total, out var available))
        {
            memoryTotal = total;
            memoryUsed = total - available;
            memoryPercent = total > 0 ? memoryUsed * 100.0 / total : double.NaN;
        }

        return new SystemMetricsSnapshot(
            Time: now,
            CpuPercent: cpu,
            MemoryPercent: memoryPercent,
            MemoryUsedBytes: memoryUsed,
            MemoryTotalBytes: memoryTotal,
            NetworkReceiveBytesPerSecond: receiveRate,
            NetworkSendBytesPerSecond: sendRate,
            Drives: ReadDrives());
    }

    private static CpuTimes? ReadCpuTimes()
    {
        if (!OperatingSystem.IsWindows())
            return null;
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
            return null;
        return new CpuTimes((ulong)idle, (ulong)kernel, (ulong)user);
    }

    private static bool TryReadMemory(out long total, out long available)
    {
        total = available = 0;
        if (!OperatingSystem.IsWindows())
            return false;
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            return false;
        total = (long)status.TotalPhys;
        available = (long)status.AvailPhys;
        return true;
    }

    private static bool TryReadNetworkBytes(out long received, out long sent)
    {
        received = sent = 0;
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                var statistics = adapter.GetIPStatistics();
                received += statistics.BytesReceived;
                sent += statistics.BytesSent;
            }
            return true;
        }
        catch (Exception exception) when (exception is NetworkInformationException or PlatformNotSupportedException)
        {
            Debug.WriteLine($"[SystemMetrics] network read failed: {exception.Message}");
            return false;
        }
    }

    private static IReadOnlyList<DriveUsage> ReadDrives()
    {
        var drives = new List<DriveUsage>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            // 네트워크·이동식 드라이브는 응답이 느리거나 멈출 수 있어 고정 드라이브만 본다.
            if (drive.DriveType != DriveType.Fixed)
                continue;
            try
            {
                if (!drive.IsReady)
                    continue;
                drives.Add(new DriveUsage(drive.Name, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[SystemMetrics] drive {drive.Name} read failed: {exception.Message}");
            }
        }
        return drives;
    }

    #region Win32
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    // FILETIME 은 64비트 정수로 받는다.
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
    #endregion
}
