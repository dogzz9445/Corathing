using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.DataContexts;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.SerialPorts;

public partial class SerialPortDataSourceOptionContext : CustomSettingsContext
{
    public static IReadOnlyList<int> CommonBaudRates { get; } = [1_200, 2_400, 4_800, 9_600, 19_200, 38_400, 57_600, 115_200, 230_400];

    public IReadOnlyList<SerialParity> Parities { get; } = Enum.GetValues<SerialParity>();

    public IReadOnlyList<SerialStopBits> StopBitsValues { get; } = Enum.GetValues<SerialStopBits>();

    public IReadOnlyList<SerialHandshake> Handshakes { get; } = Enum.GetValues<SerialHandshake>();

    /// <summary>
    /// 이 PC 의 포트 목록. 꽂혀 있지 않은 포트도 직접 입력할 수 있다.
    /// </summary>
    public ObservableCollection<string> PortNames { get; } = new();

    /// <summary>
    /// 형식·줄 끝·연결·장치 포인트 (소켓과 같은 화면).
    /// </summary>
    public LinkSettingsContext Link { get; } = new();

    [ObservableProperty]
    private string? _portName;

    [ObservableProperty]
    private int _baudRate;

    [ObservableProperty]
    private int _dataBits;

    [ObservableProperty]
    private SerialParity _parity;

    [ObservableProperty]
    private SerialStopBits _stopBits;

    [ObservableProperty]
    private SerialHandshake _handshake;

    [ObservableProperty]
    private bool _dtrEnable;

    [ObservableProperty]
    private bool _rtsEnable;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not SerialPortDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SerialPortDataSourceOption)}");
        // 공통 부분이 바뀐 것을 기반 클래스의 PropertyChanged 로 알려야 저장(OnContextChanged)이 돈다.
        Link.Changed += (_, _) => OnPropertyChanged(new PropertyChangedEventArgs(nameof(Link)));
        RefreshPortNames();
    }

    [RelayCommand]
    private void RefreshPortNames()
    {
        PortNames.Clear();
        foreach (var name in SerialPortDataSourceContext.GetPortNames())
            PortNames.Add(name);
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not SerialPortDataSourceOption option)
            return;
        option.PortName = string.IsNullOrWhiteSpace(PortName) ? null : PortName.Trim();
        option.BaudRate = BaudRate > 0 ? BaudRate : 9_600;
        option.DataBits = Math.Clamp(DataBits, 5, 8);
        option.Parity = Parity;
        option.StopBits = StopBits;
        option.Handshake = Handshake;
        option.DtrEnable = DtrEnable;
        option.RtsEnable = RtsEnable;
        Link.Apply(option);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not SerialPortDataSourceOption serialOption)
            return;
        PortName = serialOption.PortName;
        BaudRate = serialOption.BaudRate;
        DataBits = serialOption.DataBits;
        Parity = serialOption.Parity;
        StopBits = serialOption.StopBits;
        Handshake = serialOption.Handshake;
        DtrEnable = serialOption.DtrEnable;
        RtsEnable = serialOption.RtsEnable;
        Link.Load(serialOption);
    }
}
