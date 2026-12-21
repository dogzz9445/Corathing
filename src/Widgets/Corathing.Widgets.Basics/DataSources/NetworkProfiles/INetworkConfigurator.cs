using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

/// <summary>
/// 어댑터 설정을 읽고 바꾸는 OS 쪽. 테스트에서 바꿔 끼운다.
/// </summary>
public interface INetworkConfigurator
{
    IReadOnlyList<NetworkAdapterConfig> ReadAdapters();

    /// <summary>
    /// netsh 명령들(<see cref="NetworkProfileCommands.BuildCommands"/>)을 관리자 권한으로 한 번에 실행한다.
    /// </summary>
    Task<LiveActionResult> ApplyAsync(IReadOnlyList<string> netshCommands, CancellationToken cancellationToken);
}
