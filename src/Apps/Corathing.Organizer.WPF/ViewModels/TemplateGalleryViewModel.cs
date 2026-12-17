using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using MessageBoxResult = System.Windows.MessageBoxResult;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Manifests;
using Corathing.Dashboards.WPF.Services;
using Corathing.Organizer.WPF.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Organizer.WPF.ViewModels;

/// <summary>갤러리의 템플릿 카드 하나.</summary>
public partial class TemplateCardViewModel(LayoutTemplateEntry entry, string? language) : ObservableObject
{
    public LayoutTemplateEntry Entry { get; } = entry;

    public string Name { get; } = entry.Info.GetName(language) ?? entry.Id;

    public string Description { get; } = entry.Info.GetDescription(language) ?? "";

    public string Category { get; } = entry.Info.GetCategory(language) ?? "";

    public bool IsUserTemplate { get; } = entry.IsUserTemplate;

    /// <summary>이 PC 에 맞게 채운 결과 (처음 고를 때 만든다).</summary>
    public LayoutImportResult? Prepared { get; set; }
}

/// <summary>
/// 템플릿 갤러리: 템플릿을 고르면 이 PC 에 맞게 채운 배치 미리보기와 빠진 항목을 보여주고,
/// 새 프로젝트로 추가(merge)하거나 지금 보드를 통째로 바꾼다(replace, 바꾸기 전 상태 파일 백업).
/// 처음 실행하면 자동으로 열린다 (<see cref="Corathing.Contracts.Configurations.AppPreferenceState.ShowTemplateGallery"/>).
/// </summary>
public partial class TemplateGalleryViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly LayoutTemplateService _templates;

    [ObservableProperty]
    private ObservableCollection<TemplateCardViewModel> _templateCards = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddAsProjectCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReplaceAllCommand))]
    private TemplateCardViewModel? _selectedTemplate;

    /// <summary>배치 미리보기 (글자 격자).</summary>
    [ObservableProperty]
    private string _preview = "";

    /// <summary>이 PC 에 없어서 빠진 것, 그리고 문제.</summary>
    [ObservableProperty]
    private string _notes = "";

    [ObservableProperty]
    private string _statusText = "";

    /// <summary>처음 실행해서 열린 갤러리. "이걸로 시작"(replace) 이 주 버튼이 된다.</summary>
    [ObservableProperty]
    private bool _isFirstRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddAsProjectCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReplaceAllCommand))]
    private bool _isBusy;

    public string UserTemplateFolder => _templates.UserTemplateFolder;

    public TemplateGalleryViewModel(IServiceProvider services)
    {
        _services = services;
        _templates = services.GetRequiredService<LayoutTemplateService>();
        Reload();
    }

    [RelayCommand]
    private void Reload()
    {
        var problems = new List<LayoutDiagnostic>();
        var language = _services.GetService<ILocalizationService>()?.GetAppCulture()?.Name;
        var previous = SelectedTemplate?.Entry.Id;

        TemplateCards = new ObservableCollection<TemplateCardViewModel>(
            _templates.LoadTemplates(problems).Select(e => new TemplateCardViewModel(e, language)));
        SelectedTemplate = TemplateCards.FirstOrDefault(c => c.Entry.Id == previous) ?? TemplateCards.FirstOrDefault();
        StatusText = problems.Count == 0 ? "" : string.Join(Environment.NewLine, problems);
    }

    partial void OnSelectedTemplateChanged(TemplateCardViewModel? value)
    {
        if (value == null)
        {
            Preview = "";
            Notes = "";
            return;
        }

        value.Prepared ??= _templates.Prepare(value.Entry);
        var result = value.Prepared;
        Preview = result.HasErrors ? "" : LayoutPreview.Render(result);

        var notes = new StringBuilder();
        foreach (var diagnostic in result.Diagnostics)
            notes.AppendLine(diagnostic.ToString());
        Notes = notes.ToString().TrimEnd();
    }

    private bool CanApply() => !IsBusy && SelectedTemplate?.Prepared is { HasErrors: false };

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task AddAsProject() => ApplyAsync(LayoutImportMode.Merge);

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ReplaceAll()
    {
        if (!IsFirstRun)
        {
            var answer = MessageBox.Show(
                Text("Corathing.Organizer.TemplateReplaceConfirm",
                    "Replace all boards with this template? The current settings file is backed up first."),
                SelectedTemplate?.Name ?? "",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.OK)
                return;
        }
        await ApplyAsync(LayoutImportMode.Replace);
    }

    private async Task ApplyAsync(LayoutImportMode mode)
    {
        var card = SelectedTemplate;
        if (card?.Prepared == null || card.Prepared.HasErrors)
            return;

        IsBusy = true;
        try
        {
            var appState = _services.GetRequiredService<IAppStateService>();
            string? backup = mode == LayoutImportMode.Replace ? await appState.BackupStateFileAsync() : null;

            // 같은 결과를 두 번 적용하면 id 가 겹치므로, 적용할 때마다 새로 채운다.
            var result = _templates.Prepare(card.Entry);
            if (result.HasErrors)
                return;

            var message = WeakReferenceMessenger.Default.Send(new ApplyLayoutMessage(result, mode));
            var applied = message.HasReceivedResponse && await message.Response;
            if (!applied)
            {
                StatusText = Text("Corathing.Organizer.TemplateApplyFailed", "The dashboard is not ready. Try again.");
                return;
            }

            StatusText = backup == null ? "" : $"backup: {backup}";
            _services.GetRequiredService<INavigationDialogService>().GoBack();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenTemplateFolder()
    {
        var folder = UserTemplateFolder;
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = folder, UseShellExecute = true });
    }

    [RelayCommand]
    private void Close()
        => _services.GetRequiredService<INavigationDialogService>().GoBack();

    private static string Text(string key, string fallback)
    {
        var text = LocalizationService.Instance.GetString(key);
        return string.IsNullOrEmpty(text) || text == key ? fallback : text;
    }
}
