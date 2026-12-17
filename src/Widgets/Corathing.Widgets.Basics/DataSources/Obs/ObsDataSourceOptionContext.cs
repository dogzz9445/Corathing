using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.DataSources.Obs;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 링크한다). 화면: ObsDataSourceDataTemplates.xaml.

public partial class ObsDataSourceOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private string? _host;

    [ObservableProperty]
    private int _port;

    [ObservableProperty]
    private string? _password;

    [ObservableProperty]
    private int _reconnectSeconds;

    [ObservableProperty]
    private int _pollSeconds;

    /// <summary>
    /// "id = 입력 이름" 한 줄에 하나.
    /// </summary>
    [ObservableProperty]
    private string? _audioInputs;

    [ObservableProperty]
    private string? _problems;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not ObsDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ObsDataSourceOption)}");
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not ObsDataSourceOption option)
            return;
        var problems = new List<string>();
        option.Host = string.IsNullOrWhiteSpace(Host) ? "127.0.0.1" : Host.Trim();
        option.Port = Math.Clamp(Port, 0, ObsDataSourceOption.MaximumPort);
        option.Password = string.IsNullOrEmpty(Password) ? null : Password;
        option.ReconnectSeconds = Math.Clamp(ReconnectSeconds, 0, 3_600);
        option.PollSeconds = Math.Clamp(PollSeconds, 0, 3_600);
        option.AudioInputs = ObsProtocol.ParseInputLines(AudioInputs, problems);
        ObsDataSourceContext.ValidInputs(option.AudioInputs, problems);
        Problems = problems.Count == 0 ? null : string.Join(Environment.NewLine, problems);
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not ObsDataSourceOption obsOption)
            return;
        Host = obsOption.Host;
        Port = obsOption.Port;
        Password = obsOption.Password;
        ReconnectSeconds = obsOption.ReconnectSeconds;
        PollSeconds = obsOption.PollSeconds;
        AudioInputs = ObsProtocol.FormatInputLines(obsOption.AudioInputs);
    }
}
