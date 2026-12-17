using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.Sockets;

public partial class SocketDataSourceOptionContext : CustomSettingsContext
{
    public IReadOnlyList<SocketProtocol> Protocols { get; } = Enum.GetValues<SocketProtocol>();

    /// <summary>
    /// 형식·줄 끝·연결·장치 포인트 (시리얼과 같은 화면).
    /// </summary>
    public LinkSettingsContext Link { get; } = new();

    [ObservableProperty]
    private SocketProtocol _protocol;

    [ObservableProperty]
    private string? _host;

    [ObservableProperty]
    private int _port;

    [ObservableProperty]
    private int _localPort;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not SocketDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SocketDataSourceOption)}");
        // 공통 부분이 바뀐 것을 기반 클래스의 PropertyChanged 로 알려야 저장(OnContextChanged)이 돈다.
        Link.Changed += (_, _) => OnPropertyChanged(new PropertyChangedEventArgs(nameof(Link)));
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not SocketDataSourceOption option)
            return;
        option.Protocol = Protocol;
        option.Host = string.IsNullOrWhiteSpace(Host) ? null : Host.Trim();
        option.Port = Math.Clamp(Port, 0, SocketDataSourceOption.MaximumPort);
        option.LocalPort = Math.Clamp(LocalPort, 0, SocketDataSourceOption.MaximumPort);
        Link.Apply(option);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not SocketDataSourceOption socketOption)
            return;
        Protocol = socketOption.Protocol;
        Host = socketOption.Host;
        Port = socketOption.Port;
        LocalPort = socketOption.LocalPort;
        Link.Load(socketOption);
    }
}
