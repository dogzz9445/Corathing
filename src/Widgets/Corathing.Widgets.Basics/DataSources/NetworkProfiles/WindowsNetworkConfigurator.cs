using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;

using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

/// <summary>
/// .NET 기본 API 로 어댑터 설정을 읽고, netsh 를 관리자 권한(UAC 창)으로 실행해 바꾼다.
/// </summary>
public sealed class WindowsNetworkConfigurator : INetworkConfigurator
{
    private const int ErrorCancelled = 1223;

    public IReadOnlyList<NetworkAdapterConfig> ReadAdapters()
    {
        var result = new List<NetworkAdapterConfig>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            IPInterfaceProperties properties;
            try
            {
                properties = adapter.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            var dhcp = false;
            try
            {
                dhcp = properties.GetIPv4Properties()?.IsDhcpEnabled ?? false;
            }
            catch (Exception exception) when (exception is NetworkInformationException or PlatformNotSupportedException)
            {
                // IPv4 를 안 쓰는 어댑터, 또는 Windows 가 아님
            }

            result.Add(new NetworkAdapterConfig(
                adapter.Name,
                adapter.Description,
                adapter.OperationalStatus == OperationalStatus.Up,
                dhcp,
                properties.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => new NetworkAdapterAddress(a.Address.ToString(), a.IPv4Mask?.ToString() ?? ""))
                    .ToList(),
                properties.GatewayAddresses
                    .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(g => g.Address.ToString())
                    .Where(g => g != "0.0.0.0")
                    .ToList(),
                properties.DnsAddresses
                    .Where(d => d.AddressFamily == AddressFamily.InterNetwork)
                    .Select(d => d.ToString())
                    .ToList()));
        }
        return result;
    }

    public async Task<LiveActionResult> ApplyAsync(IReadOnlyList<string> netshCommands, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            return LiveActionResult.Fail("changing IP settings works only on Windows.");

        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = NetworkProfileCommands.BuildCmdArguments(netshCommands),
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            return LiveActionResult.Fail("the administrator prompt was cancelled.");
        }
        if (process == null)
            return LiveActionResult.Fail("could not start netsh.");

        using (process)
        {
            await process.WaitForExitAsync(cancellationToken);
            int exitCode;
            try
            {
                exitCode = process.ExitCode;
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
            {
                // 권한이 다른 프로세스라 종료 코드를 못 읽으면 적용 후 다시 읽은 설정으로 판단한다.
                return LiveActionResult.Ok();
            }
            return exitCode == 0
                ? LiveActionResult.Ok()
                : LiveActionResult.Fail($"netsh failed (exit code {exitCode}). Check the adapter name and the addresses.");
        }
    }
}
