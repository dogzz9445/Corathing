using Corathing.Widgets.Basics.DataSources.SystemMetrics;

namespace Corathing.Contracts.Utils.Tests;

public class SystemMetricsMathTests
{
    [Fact]
    public void CpuPercent_uses_kernel_time_that_includes_idle()
    {
        // 구간: idle 60, kernel 80 (idle 포함), user 20 → 전체 100 중 40 사용
        var previous = new CpuTimes(Idle: 1000, Kernel: 2000, User: 500);
        var current = new CpuTimes(Idle: 1060, Kernel: 2080, User: 520);

        Assert.Equal(40, SystemMetricsMath.CpuPercent(previous, current), precision: 6);
    }

    [Fact]
    public void CpuPercent_is_nan_when_no_time_passed_or_counters_go_back()
    {
        var times = new CpuTimes(10, 20, 30);
        Assert.True(double.IsNaN(SystemMetricsMath.CpuPercent(times, times)));
        Assert.True(double.IsNaN(SystemMetricsMath.CpuPercent(times, new CpuTimes(5, 20, 30))));
    }

    [Fact]
    public void Rate_is_bytes_per_second_and_zero_when_counter_drops()
    {
        Assert.Equal(512, SystemMetricsMath.Rate(1000, 2024, TimeSpan.FromSeconds(2)));
        Assert.Equal(0, SystemMetricsMath.Rate(5000, 100, TimeSpan.FromSeconds(1)));
        Assert.True(double.IsNaN(SystemMetricsMath.Rate(0, 100, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(150 * 1024 * 1024, "150 MB")]
    [InlineData(3.5 * 1024 * 1024 * 1024, "3.5 GB")]
    public void FormatBytes_scales_by_1024(double bytes, string expected)
    {
        Assert.Equal(expected, SystemMetricsMath.FormatBytes(bytes));
    }

    [Fact]
    public void Format_helpers_show_dash_for_missing_values()
    {
        Assert.Equal("-", SystemMetricsMath.FormatPercent(double.NaN));
        Assert.Equal("-", SystemMetricsMath.FormatRate(double.NaN));
        Assert.Equal("42%", SystemMetricsMath.FormatPercent(41.6));
        Assert.Equal("2.0 KB/s", SystemMetricsMath.FormatRate(2048));
    }

    [Theory]
    [InlineData("c", @"C:\")]
    [InlineData("C:", @"C:\")]
    [InlineData(@"d:\", @"D:\")]
    [InlineData(@"C:\Mount\Data", @"C:\Mount\Data\")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void NormalizeDriveName_accepts_common_spellings(string? input, string? expected)
    {
        Assert.Equal(expected, SystemMetricsMath.NormalizeDriveName(input));
    }

    [Fact]
    public void FindDrive_falls_back_to_system_drive()
    {
        var snapshot = new SystemMetricsSnapshot(
            DateTime.Now, 0, 0, 0, 0, 0, 0,
            [new DriveUsage(@"C:\", 100, 40), new DriveUsage(@"D:\", 200, 50)]);

        Assert.Equal(@"D:\", snapshot.FindDrive("d", @"C:\")?.Name);
        Assert.Equal(@"C:\", snapshot.FindDrive(null, @"C:\")?.Name);
        Assert.Null(snapshot.FindDrive("Z", @"C:\"));
        Assert.Equal(60, snapshot.FindDrive(null, @"C:\")!.UsedPercent);
    }

    [Fact]
    public void MetricHistory_keeps_latest_values_in_order()
    {
        var history = new MetricHistory(3);
        history.Add(1);
        history.Add(2);
        Assert.Equal([1, 2], history.ToArray());

        history.Add(3);
        history.Add(4);
        Assert.Equal([2, 3, 4], history.ToArray());

        history.Resize(2);
        Assert.Equal([3, 4], history.ToArray());

        history.Resize(4);
        history.Add(5);
        Assert.Equal([3, 4, 5], history.ToArray());

        history.Clear();
        Assert.Empty(history.ToArray());
    }
}
