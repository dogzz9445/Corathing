using System.IO;
using System.IO.Ports;

using CommunityToolkit.Mvvm.Messaging.Messages;

using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Manifests;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Organizer.WPF.Services;

/// <summary>
/// 대시보드에 매니페스트 변환 결과를 적용해 달라는 요청. 실행 중인 화면(DashboardViewModel)이 받아서
/// 위젯 컨텍스트를 정리·생성하고 상태를 저장한 뒤 성공 여부를 답한다.
/// </summary>
public sealed class ApplyLayoutMessage(LayoutImportResult result, LayoutImportMode mode) : AsyncRequestMessage<bool>
{
    public LayoutImportResult Result { get; } = result;

    public LayoutImportMode Mode { get; } = mode;
}

/// <summary>
/// 템플릿 갤러리와 명령줄이 같이 쓰는 레이아웃 도구: 템플릿 폴더, 이 PC 환경, 변환기.
/// 템플릿 폴더는 앱 옆 <c>Templates</c>(기본 템플릿)와 앱 데이터 폴더의 <c>Templates</c>(사용자·AI 템플릿) 두 곳.
/// 설계 배경: docs/whitepaper.md 7장 "템플릿".
/// </summary>
public sealed class LayoutTemplateService(IServiceProvider services)
{
    public string BundledTemplateFolder => Path.Combine(AppContext.BaseDirectory, LayoutTemplateLibrary.FolderName);

    public string UserTemplateFolder
    {
        get
        {
            var appData = services.GetRequiredService<IStorageService>().GetAppDataPath();
            return string.IsNullOrEmpty(appData)
                ? BundledTemplateFolder
                : Path.Combine(appData, LayoutTemplateLibrary.FolderName);
        }
    }

    public IReadOnlyList<LayoutTemplateEntry> LoadTemplates(List<LayoutDiagnostic>? problems = null)
        => LayoutTemplateLibrary.Load([BundledTemplateFolder, UserTemplateFolder], problems);

    /// <summary>이 PC(폴더·앱·시리얼 포트)와 앱 언어로 템플릿을 채우는 설정.</summary>
    public LayoutTemplateOptions CreateTemplateOptions()
    {
        var language = services.GetService<ILocalizationService>()?.GetAppCulture()?.Name;
        return new LayoutTemplateOptions(new TemplateEnvironment(SafeGetPortNames), language);
    }

    public LayoutManifestConverter CreateConverter()
    {
        var packageService = services.GetRequiredService<IPackageService>();
        return new LayoutManifestConverter(
            new WidgetTypeRegistry(packageService.GetAvailableWidgets()),
            new DataSourceTypeRegistry(packageService.GetAvailableDataSources()),
            assembly => packageService.GetPackageReferenceState(assembly));
    }

    /// <summary>템플릿을 이 PC 에 맞게 채우고 내부 상태로 바꾼다. 빠진 항목은 경고, 문제는 오류 진단으로 결과에 남는다.</summary>
    public LayoutImportResult Prepare(LayoutTemplateEntry entry)
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = entry.Instantiate(CreateTemplateOptions(), diagnostics);
        LayoutImportResult result;
        if (manifest == null)
        {
            result = new LayoutImportResult();
        }
        else
        {
            result = CreateConverter().ToState(manifest);
        }
        result.Diagnostics.InsertRange(0, diagnostics);
        return result;
    }

    private static IEnumerable<string> SafeGetPortNames()
    {
        try
        {
            return SerialPort.GetPortNames();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return [];
        }
    }
}
