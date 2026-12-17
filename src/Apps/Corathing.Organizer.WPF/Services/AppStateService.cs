using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Shapes;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Configurations;
using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Exetensions;
using Corathing.Contracts.Utils.Factories;
using Corathing.Contracts.Utils.Secrets;
using Corathing.Organizer.WPF.Models;

using Microsoft.Extensions.DependencyInjection;

using Windows.ApplicationModel.Calls;

using MessageBox = System.Windows.MessageBox;
using Path = System.IO.Path;

namespace Corathing.Organizer.WPF.Services;

#pragma warning disable CS8601 // Possible null reference assignment.

public class AppStateService : IAppStateService
{
    #region Readonly Properties
    private readonly IServiceProvider _services;

    private const string AppSettingsFilename = "appsettings.json";
    private const string OrganizerSettingsFilename = "cora-organizer-settings.json";


    private const string AppStateJsonDomBase = """
        {
            "Preferences": {},
            "Packages": {},
            "Dashboards": {}
        }
        """;

    private readonly JsonSerializerOptions _serializerOptions =
        new JsonSerializerOptions()
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            WriteIndented = true,
        };

    private readonly JsonDocumentOptions _documentOptions =
        new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip
        };
    #endregion

    #region Cached Properties
    private AppSettings? _cachedAppSettings;
    private AppPreferenceState? _cachedAppPreferenceState;
    private AppPackageState? _cachedAppPackageState;
    private AppDashboardState? _cachedAppDashboardState;
    private JsonNode? _cachedAppStateDom;
    private object _lockAppState;
    #endregion

    public AppStateService(IServiceProvider services)
    {
        _services = services;
    }

    public async Task InitializeAsync()
    {
        await ReadOrCreateAppSettingsFromAppPath();
        await ReadOrCreateAppStateByAppSettings();
    }

    public AppSettings GetAppSettings()
    {
        if (_cachedAppSettings != null)
            return _cachedAppSettings;

        ReadOrCreateAppSettingsFromAppPath().Wait();

        ArgumentNullException.ThrowIfNull(_cachedAppSettings);

        return _cachedAppSettings;
    }

    public async void UpdateAppSettings(AppSettings appSettings)
    {
        _cachedAppSettings = appSettings;
        await WriteAppSettingsToAppPath(appSettings);

        await ReadOrCreateAppStateByAppSettings();
    }

    public List<ProjectState> GetProjects()
    {
        return GetAppDashboardState().Projects;
    }

    public AppPreferenceState GetAppPreferenceState()
    {
        if (_cachedAppPreferenceState != null)
            return _cachedAppPreferenceState;

        ArgumentNullException.ThrowIfNull(_cachedAppPreferenceState);

        // FIXME:
        // 없을 경우 Read 하도록
        return _cachedAppPreferenceState;
    }

    public AppPackageState GetAppPackageState()
    {
        if (_cachedAppPackageState != null)
            return _cachedAppPackageState;

        ArgumentNullException.ThrowIfNull(_cachedAppPackageState);

        // FIXME:
        // 없을 경우 Read 하도록
        return _cachedAppPackageState;
    }

    public AppDashboardState GetAppDashboardState()
    {
        if (_cachedAppDashboardState != null)
            return _cachedAppDashboardState;

        ArgumentNullException.ThrowIfNull(_cachedAppDashboardState);
        // FIXME:
        // 없을 경우 Read 하도록
        return _cachedAppDashboardState;
    }

    public bool TryGetPackage(Guid id, out PackageState package)
    {
        if (_cachedAppPackageState == null)
            ReadOrCreateAppStateByAppSettings().Wait();

        ArgumentNullException.ThrowIfNull(_cachedAppPackageState);

        return _cachedAppPackageState.CachedPackages.TryGetValue(id, out package);
    }

    public bool TryGetDataSource(Guid id, out DataSourceState dataSource)
    {
        if (_cachedAppDashboardState == null)
            ReadOrCreateAppStateByAppSettings().Wait();

        ArgumentNullException.ThrowIfNull(_cachedAppDashboardState);

        return _cachedAppDashboardState.CachedDataSources.TryGetValue(id, out dataSource);
    }

    public bool TryGetProject(Guid id, out ProjectState project)
    {
        if (_cachedAppDashboardState == null)
            ReadOrCreateAppStateByAppSettings().Wait();

        ArgumentNullException.ThrowIfNull(_cachedAppDashboardState);

        return _cachedAppDashboardState.CachedProjects.TryGetValue(id, out project);
    }

    public bool TryGetWorkflow(Guid id, out WorkflowState workflow)
    {
        if (_cachedAppDashboardState == null)
            ReadOrCreateAppStateByAppSettings().Wait();

        ArgumentNullException.ThrowIfNull(_cachedAppDashboardState);

        return _cachedAppDashboardState.CachedWorkflows.TryGetValue(id, out workflow);
    }

    public bool TryGetWidget(Guid id, out WidgetState widget)
    {
        if (_cachedAppDashboardState == null)
            ReadOrCreateAppStateByAppSettings().Wait();

        ArgumentNullException.ThrowIfNull(_cachedAppDashboardState);

        return _cachedAppDashboardState.CachedWidgets.TryGetValue(id, out widget);
    }

    public async void UpdatePackage(PackageState package)
    {
        if (_cachedAppPackageState == null)
            await ReadOrCreateAppStateByAppSettings();

        _cachedAppPackageState?.UpdatePackage(package);

        await PendingWriteAppState();
    }

    public async void UpdateDataSource(DataSourceState dataSource)
    {
        if (_cachedAppDashboardState == null)
            await ReadOrCreateAppStateByAppSettings();

        _cachedAppDashboardState?.UpdateDataSource(dataSource);

        await PendingWriteAppState();
    }

    public async void UpdateProject(ProjectState project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (_cachedAppDashboardState == null)
            await ReadOrCreateAppStateByAppSettings();

        _cachedAppDashboardState?.UpdateProject(project);

        await PendingWriteAppState();
    }

    public async void UpdateWorkflow(WorkflowState workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        if (_cachedAppDashboardState == null)
            await ReadOrCreateAppStateByAppSettings();

        _cachedAppDashboardState?.UpdateWorkflow(workflow);

        await PendingWriteAppState();
    }

    public async void UpdateWidget(WidgetState widget)
    {
        ArgumentNullException.ThrowIfNull(widget);

        if (_cachedAppDashboardState == null)
            await ReadOrCreateAppStateByAppSettings();

        _cachedAppDashboardState?.UpdateWidget(widget);

        await PendingWriteAppState();
    }

    public ProjectState CreateAddProject()
    {
        var project = ProjectState.Create();
        _cachedAppDashboardState?.UpdateProject(project);
        return project;
    }

    public WorkflowState CreateAddWorkflow()
    {
        var workflow = WorkflowState.Create();
        _cachedAppDashboardState?.UpdateWorkflow(workflow);
        return workflow;
    }

    public ProjectState CloneProject(Guid originalProjectId)
    {
        if (!TryGetProject(originalProjectId, out var originalProject))
        {
            // TODO:
            // Change Exception Type;
            throw new Exception();
        }
        return CloneProject(originalProject);
    }

    /// <summary>
    /// 프로젝트를 워크플로우/위젯까지 통째로 복사한다.
    /// 복사된 워크플로우와 위젯은 상태에 등록되지만, 프로젝트 자체는 호출자가
    /// (이름 등을 바꾼 뒤) <see cref="UpdateProject(ProjectState)"/> 로 등록한다.
    /// </summary>
    public ProjectState CloneProject(ProjectState originalProject)
    {
        ArgumentNullException.ThrowIfNull(originalProject);

        var cloneProject = ProjectState.Create();
        cloneProject.CoreSettings.Name = originalProject.CoreSettings?.Name ?? cloneProject.CoreSettings.Name;

        foreach (var originalWorkflowId in originalProject.WorkflowIds)
        {
            // 상태 파일에서 이미 사라진 워크플로우 Id 는 건너뛴다.
            if (!TryGetWorkflow(originalWorkflowId, out var originalWorkflow))
                continue;

            var workflowState = CloneWorkflow(originalWorkflow);
            cloneProject.WorkflowIds.Add(workflowState.Id);

            if (originalProject.SelectedWorkflowId == originalWorkflowId)
                cloneProject.SelectedWorkflowId = workflowState.Id;
        }
        return cloneProject;
    }

    public WorkflowState CloneWorkflow(Guid originalWorkflowId)
    {
        if (!TryGetWorkflow(originalWorkflowId, out var originalWorkflow))
        {
            // TODO:
            // Change Exception Type
            throw new Exception();
        }
        return CloneWorkflow(originalWorkflow);
    }

    /// <summary>
    /// 워크플로우를 위젯까지 복사해 새 Id 로 등록한다.
    /// 위젯은 레이아웃(위치/크기), 제목, 배경, CustomSettings 까지 깊은 복사되고,
    /// 위젯이 참조하는 DataSource 는 복사하지 않고 원본과 공유한다.
    /// </summary>
    public WorkflowState CloneWorkflow(WorkflowState workflowState)
    {
        ArgumentNullException.ThrowIfNull(workflowState);

        var cloneWorkflow = WorkflowState.Create();
        cloneWorkflow.CoreSettings.Name = workflowState.CoreSettings?.Name ?? cloneWorkflow.CoreSettings.Name;
        cloneWorkflow.MaxColumns = workflowState.MaxColumns;
        cloneWorkflow.VisibleRows = workflowState.VisibleRows;

        foreach (var originalWidgetId in workflowState.WidgetIds)
        {
            // 상태 파일에서 이미 사라진 위젯 Id 는 건너뛴다.
            if (!TryGetWidget(originalWidgetId, out var originalWidget))
                continue;

            var cloneWidget = originalWidget.CloneAsNew();
            _cachedAppDashboardState?.UpdateWidget(cloneWidget);
            cloneWorkflow.WidgetIds.Add(cloneWidget.Id);
        }

        _cachedAppDashboardState?.UpdateWorkflow(cloneWorkflow);

        _ = PendingWriteAppState();
        return cloneWorkflow;
    }

    public void RemovePackage(Guid packageId, bool removeReferencedWidgets = false)
    {
        if (!TryGetPackage(packageId, out var package))
        {
            // TODO:
            // Change Exception Type
            throw new Exception();
        }
        RemovePackage(package, removeReferencedWidgets);
    }

    public async void RemovePackage(PackageState package, bool removeReferencedWidgets = false)
    {
        if (removeReferencedWidgets)
        {
            GetAppDashboardState()
                .Widgets
                .Where(w => w.PackageReference.PackageId == package.Id)
                .ToList()
                .ForEach(RemoveWidget);
        }
        _cachedAppPackageState?.RemovePackage(package);

        await PendingWriteAppState();
    }

    public void RemoveDataSource(Guid dataSourceId)
    {
        if (!TryGetDataSource(dataSourceId, out var dataSource))
        {
            // TODO:
            // Change Exception Types
            throw new Exception();
        }
        RemoveDataSource(dataSource);
    }

    public async void RemoveDataSource(DataSourceState dataSource)
    {
        _cachedAppDashboardState?.RemoveDataSource(dataSource);

        await PendingWriteAppState();
    }

    public void RemoveProject(Guid projectId)
    {
        if (!TryGetProject(projectId, out var project))
        {
            // TODO:
            // Change Exception Type;
            throw new Exception();
        }
        RemoveProject(project);
    }

    public async void RemoveProject(ProjectState project)
    {
        foreach (var workflowId in project.WorkflowIds)
        {
            RemoveWorkflow(workflowId);
        }
        _cachedAppDashboardState?.RemoveProject(project);

        await PendingWriteAppState();
    }

    public void RemoveWorkflow(Guid workflowId)
    {
        if (!TryGetWorkflow(workflowId, out var workflow))
        {
            return;
        }
        RemoveWorkflow(workflow);
    }

    public async void RemoveWorkflow(WorkflowState workflow)
    {
        foreach (var widgetId in workflow.WidgetIds)
        {
            RemoveWidget(widgetId);
        }
        _cachedAppDashboardState?.RemoveWorkflow(workflow);

        await PendingWriteAppState();
    }

    public void RemoveWidget(Guid widgetId)
    {
        if (!TryGetWidget(widgetId, out var widget))
        {
            return;
        }
        RemoveWidget(widget);
    }

    public async void RemoveWidget(WidgetState widget)
    {
        _cachedAppDashboardState?.RemoveWidget(widget);

        await PendingWriteAppState();
    }

    #region Private Methods
    private string GetOrganizerSettingsFilename()
    {
        AppSettings appSettings = GetAppSettings();

        // Read or Create AppState Data
        if ((appSettings.UseCustomConfiguration ?? false) &&
            !string.IsNullOrEmpty(appSettings.CustomConfigurationFilename))
        {
            return appSettings.CustomConfigurationFilename;
        }
        else
        {
            var storageService = _services.GetService<IStorageService>();
            string appDataPath = storageService.GetAppDataPath();
            return Path.Combine(appDataPath, OrganizerSettingsFilename);
        }
    }


    private async Task<AppSettings?> ReadOrCreateAppSettingsFromAppPath()
    {
        if (!File.Exists(AppSettingsFilename))
        {
            var appSettings = AppSettingsFactory.Create();
            // 읽을 때 Corathing:Organizer 경로로 읽으므로 같은 구조로 써야 다음 실행에서 깨지지 않는다.
            var rootNode = new JsonObject
            {
                ["Corathing"] = new JsonObject
                {
                    ["Organizer"] = JsonSerializer.SerializeToNode(appSettings, _serializerOptions)
                }
            };
            await File.WriteAllTextAsync(AppSettingsFilename, rootNode.ToJsonString(_serializerOptions));
            _cachedAppSettings = appSettings;
            return appSettings;
        }
        else
        {
            using var fileStream = File.Open(AppSettingsFilename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var streamReader = new StreamReader(fileStream, Encoding.UTF8);
            var json = await streamReader.ReadToEndAsync();
            using var document = JsonDocument.Parse(json, _documentOptions);
            var appSettings = document.RootElement
                .GetProperty("Corathing")
                .GetProperty("Organizer")
                .Deserialize<AppSettings>();
            _cachedAppSettings = appSettings;
            return appSettings;
        }
    }

    private async Task WriteAppSettingsToAppPath(AppSettings appSettings)
    {
        if (appSettings == null)
            return;

        string jsonString = await File.ReadAllTextAsync(AppSettingsFilename, Encoding.UTF8);

        var rootNode = JsonNode.Parse(jsonString);

        rootNode["Corathing"]["Organizer"].ReplaceWith(appSettings);
        var json = rootNode.ToJsonString(_serializerOptions);

        await File.WriteAllTextAsync(AppSettingsFilename, json, Encoding.UTF8);
    }

    private async Task ReadOrCreateAppStateByAppSettings()
    {
        await ReadOrCreateAppStateFromPath(GetOrganizerSettingsFilename());
    }

    private async Task ReadOrCreateAppStateFromPath(string path)
    {
        _isReading = true;
        try
        {
            await ReadOrCreateAppStateFromPathInternal(path);
        }
        finally
        {
            // 예외나 조기 return 으로 플래그가 남으면 이후 모든 저장이 무한 대기하게 된다.
            _isReading = false;
        }
    }

    private async Task ReadOrCreateAppStateFromPathInternal(string path)
    {
        if (!File.Exists(path))
        {
            if (!Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(path))))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            }

            _cachedAppPreferenceState = AppPreferenceStateFactory.Create();
            _cachedAppPackageState = AppPackageStateFactory.Create();
            _cachedAppDashboardState = AppDashboardStateFactory.Create();

            JsonNode rootNode = JsonNode.Parse(AppStateJsonDomBase);
            rootNode["Preferences"]?.ReplaceWith(_cachedAppPreferenceState);
            rootNode["Packages"]?.ReplaceWith(_cachedAppPackageState);
            rootNode["Dashboards"]?.ReplaceWith(_cachedAppDashboardState);

            await File.WriteAllTextAsync(path, rootNode.ToJsonString(_serializerOptions));
        }
        else
        {
            using var fileStream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var streamReader = new StreamReader(fileStream);
            var json = await streamReader.ReadToEndAsync();
            using var document = JsonDocument.Parse(json, _documentOptions);

            // TODO:
            // Document 에 내용이 없으면 리턴 가능하게
            if (document == null)
                return;

            _cachedAppPreferenceState = document.RootElement
                .GetProperty("Preferences")
                .Deserialize<AppPreferenceState>();
            _cachedAppPackageState = document.RootElement
                .GetProperty("Packages")
                .Deserialize<AppPackageState>();
            _cachedAppDashboardState = document.RootElement
                .GetProperty("Dashboards")
                .Deserialize<AppDashboardState>();

            _cachedAppPackageState?.RefreshCache();
            _cachedAppDashboardState?.RefreshCache();
        }
    }

    bool _isPending = false;
    bool _isReading = false;
    bool _isWriting = false;
    bool _isDirty = false;

    private async Task PendingWriteAppState()
    {
        // 이미 대기 중인 저장이 있으면 dirty 표시만 남긴다.
        // 대기 중인 저장이 쓰기를 시작한 뒤에 들어온 변경도 루프에서 한 번 더 저장된다.
        _isDirty = true;
        if (_isPending)
            return;
        _isPending = true;

        try
        {
            while (_isDirty)
            {
                while (_isWriting || _isReading)
                {
                    await Task.Delay(1);
                }
                _isDirty = false;
                await WrtieAppState();
            }
        }
        finally
        {
            _isPending = false;
        }
    }

    public async void Flush()
    {
        await PendingWriteAppState();
    }

    public async Task FlushAsync()
    {
        await PendingWriteAppState();
        // 다른 호출이 이미 저장 중이었다면(PendingWriteAppState 가 바로 반환) 그 저장이 끝날 때까지 기다린다.
        while (_isPending || _isWriting)
        {
            await Task.Delay(1);
        }
    }

    public string GetStateFilePath()
        => Path.GetFullPath(GetOrganizerSettingsFilename());

    public async Task<string?> BackupStateFileAsync()
    {
        var path = GetStateFilePath();
        if (!File.Exists(path))
            return null;

        var backupPath = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bak";
        await using var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        await using var target = File.Create(backupPath);
        await source.CopyToAsync(target);
        return backupPath;
    }

    public async void UpdateForce()
    {
        await WrtieAppState();
    }

    private async Task WrtieAppState()
    {
        _isWriting = true;
        try
        {
            await WriteAppStateInternal();
        }
        finally
        {
            _isWriting = false;
        }
    }

    private async Task WriteAppStateInternal()
    {
        using var fileStream = File.Open(GetOrganizerSettingsFilename(), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        using var streamReader = new StreamReader(fileStream, Encoding.UTF8);
        var json = await streamReader.ReadToEndAsync();
        if (string.IsNullOrEmpty(json))
            json = AppStateJsonDomBase;

        var rootNode = JsonNode.Parse(json);

        rootNode["Preferences"].ReplaceWith(_cachedAppPreferenceState);
        rootNode["Packages"].ReplaceWith(_cachedAppPackageState);
        // ReplaceWith(객체) 는 JsonObject 가 아니라 객체를 감싼 JsonValue 를 넣어서 안을 고칠 수 없다.
        // 같은 옵션으로 JsonObject 로 바꿔 넣은 뒤 비밀 값을 감싼다. 결과 JSON 은 전과 같다.
        var dashboards = JsonSerializer.SerializeToNode(_cachedAppDashboardState, _serializerOptions);
        ProtectSecrets(dashboards);
        rootNode["Dashboards"] = dashboards;

        fileStream.SetLength(0);
        fileStream.Seek(0, SeekOrigin.Begin);
        await fileStream.WriteAsync(Encoding.UTF8.GetBytes(rootNode.ToJsonString(_serializerOptions)));
    }

    /// <summary>
    /// 옵션의 비밀 값(토큰·비밀번호)을 파일에 쓰기 전에 감싼다. 메모리의 상태는 평문 그대로 (백서 D-29).
    /// </summary>
    private void ProtectSecrets(JsonNode? dashboards)
    {
        var secrets = _services.GetService<ISecretService>();
        var packageService = _services.GetService<IPackageService>();
        if (secrets == null || packageService == null)
            return;

        SecretOptions.ProtectDashboard(
            dashboards,
            packageService.GetDataSourceCustomSettingsType,
            packageService.GetWidgetCustomSettingsType,
            secrets);
    }

    private async Task UpdateInternal(AppDashboardState appState)
    {

    }

    #endregion

    #region Manage Contexts

    //TODO:

    #endregion
}
#pragma warning restore CS8601 // Possible null reference assignment.
