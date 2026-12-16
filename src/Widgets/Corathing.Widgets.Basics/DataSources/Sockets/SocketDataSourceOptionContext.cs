using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.DataSources.Sockets;

public partial class SocketDataSourceOptionContext : CustomSettingsContext
{
    public IReadOnlyList<SocketProtocol> Protocols { get; } = Enum.GetValues<SocketProtocol>();

    public IReadOnlyList<SocketPayloadFormat> Formats { get; } = Enum.GetValues<SocketPayloadFormat>();

    public IReadOnlyList<SocketLineEnding> LineEndings { get; } = Enum.GetValues<SocketLineEnding>();

    [ObservableProperty]
    private SocketProtocol _protocol;

    [ObservableProperty]
    private string? _host;

    [ObservableProperty]
    private int _port;

    [ObservableProperty]
    private int _localPort;

    [ObservableProperty]
    private SocketPayloadFormat _format;

    [ObservableProperty]
    private SocketLineEnding _lineEnding;

    [ObservableProperty]
    private bool _autoConnect;

    [ObservableProperty]
    private int _reconnectSeconds;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not SocketDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SocketDataSourceOption)}");
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not SocketDataSourceOption option)
            return;
        option.Protocol = Protocol;
        option.Host = string.IsNullOrWhiteSpace(Host) ? null : Host.Trim();
        option.Port = Math.Clamp(Port, 0, SocketDataSourceOption.MaximumPort);
        option.LocalPort = Math.Clamp(LocalPort, 0, SocketDataSourceOption.MaximumPort);
        option.Format = Format;
        option.LineEnding = LineEnding;
        option.AutoConnect = AutoConnect;
        option.ReconnectSeconds = Math.Clamp(ReconnectSeconds, 0, 3_600);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not SocketDataSourceOption socketOption)
            return;
        Protocol = socketOption.Protocol;
        Host = socketOption.Host;
        Port = socketOption.Port;
        LocalPort = socketOption.LocalPort;
        Format = socketOption.Format;
        LineEnding = socketOption.LineEnding;
        AutoConnect = socketOption.AutoConnect;
        ReconnectSeconds = socketOption.ReconnectSeconds;
    }
}
