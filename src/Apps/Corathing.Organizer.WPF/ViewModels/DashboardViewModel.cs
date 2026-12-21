using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Messages;
using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Manifests;
using Corathing.Dashboards.WPF.Controls;
using Corathing.Organizer.WPF.Controls;
using Corathing.Organizer.WPF.Extensions;
using Corathing.Organizer.WPF.Models;
using Corathing.Organizer.WPF.Services;
using Corathing.Organizer.WPF.Views;

using Microsoft.Extensions.DependencyInjection;

using NuGet.Packaging;

using Wpf.Ui;

using static MaterialDesignThemes.Wpf.Theme.ToolBar;

using Application = System.Windows.Application;

namespace Corathing.Organizer.WPF.ViewModels;

/// <summary>
/// View model for dashboards
/// Implements the <see cref="Infrastructure.ViewModelBase" />
/// Implements the <see cref="WpfDashboardControl.Dashboards.IDashboardConfigurationHandler" />
/// </summary>
/// <seealso cref="Infrastructure.ViewModelBase" />
/// <seealso cref="WpfDashboardControl.Dashboards.IDashboardConfigurationHandler" />
public partial class DashboardViewModel : ObservableObject, IRecipient<ApplyLayoutMessage>, IRecipient<CreateWidgetRequestMessage>
{
    #region Private Fields
    private IServiceProvider _services;

    [ObservableProperty]
    private ObservableCollection<ProjectContext>? _projects;

    [ObservableProperty]
    private ProjectContext _selectedProject;

    [ObservableProperty]
    private ObservableCollection<MenuItemViewModel> _addWidgetMenuItemViewModels;

    /// <summary>
    /// Gets or sets a value indicating whether [dashboard selector uncheck].
    /// </summary>
    /// <value><c>true</c> if [dashboard selector uncheck]; otherwise, <c>false</c>.</value>
    [ObservableProperty]
    private bool? _dashboardSelectorUncheck;

    /// <summary>
    /// Gets or sets a value indicating whether [edit mode].
    /// </summary>
    /// <value><c>true</c> if [edit mode]; otherwise, <c>false</c>.</value>
    [ObservableProperty]
    private bool? _editMode;

    #endregion Private Fields

    #region Contructors
    public DashboardViewModel()
    {
        Projects = new ObservableCollection<ProjectContext>();
        AddWidgetMenuItemViewModels = new ObservableCollection<MenuItemViewModel>();
    }
    #endregion

    #region Public Properties

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (Projects != null)
        {
            foreach (var project in Projects)
            {
                project.EditMode = EditMode;
            }
        }
    }

    [RelayCommand]
    public void ToggleEditDashboard()
    {
        EditMode = !EditMode;
    }

    [RelayCommand]
    public void AddWidget(ICoraWidgetInfo info)
    {
        if (SelectedProject == null)
            return;
        if (SelectedProject.SelectedWorkflow == null)
            return;
        SelectedProject.SelectedWorkflow.AddWidget(info);
    }

    [RelayCommand]
    public void AddWorkflow()
    {
        if (SelectedProject == null)
            return;
        SelectedProject.AddWorkflow();
    }

    [RelayCommand]
    public void AddProject()
    {
        var projectContext = ProjectContext.Create();
        Projects?.Add(projectContext);
    }

    [RelayCommand]
    public async Task OpenOrganizerSettings()
    {
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<OrganizerSettingsView>();
    }

    [RelayCommand]
    public async Task OpenTemplateGallery()
    {
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<TemplateGalleryView>();
    }

    [RelayCommand]
    public async Task OpenProjectSettings()
    {
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<ProjectSettingsView>();
    }

    [RelayCommand]
    public async Task OpenWorkflowSettings()
    {
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<WorkflowSettingsView>();
    }

    [RelayCommand]
    public async Task OpenPackageManagementView()
    {
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<PackageManagementView>();
    }

    [RelayCommand]
    public async Task ConfigureWidget(WidgetHost widget)
    {
        if (SelectedProject == null)
            return;
        if (SelectedProject.SelectedWorkflow == null)
            return;

        await SelectedProject.SelectedWorkflow.ConfigureWidget(widget);
    }

    [RelayCommand]
    public void RemoveWidget(WidgetHost widget)
    {
        SelectedProject?.SelectedWorkflow?.RemoveWidget(widget);
    }

    [RelayCommand]
    public void ConfigureWorkflow(WorkflowContext context)
    {
        //SelectedProject?.SelectedWorkflow?.ConfigureWorkflow();
    }

    [RelayCommand]
    public void RemoveWorkflow(WorkflowContext context)
    {
        SelectedProject?.RemoveWorkflow(context);
    }

    [RelayCommand]
    public void CloseWindow(Window? window)
    {
        if (window is Window)
        {
            window.Close();
        }
    }

    #endregion Public Properties

    #region Public Methods

    /// <summary>
    /// Starts this instance.
    /// </summary>
    /// <returns>Task.</returns>
    public Task Start(IServiceProvider services)
    {
        _services = services;

        UpdateAvailableWidgets();
        UpdateDashboard();

        // Loaded 가 다시 올 수 있으므로 (창 재배치 등) 한 번만 등록한다.
        if (!WeakReferenceMessenger.Default.IsRegistered<ApplyLayoutMessage>(this))
            WeakReferenceMessenger.Default.Register<ApplyLayoutMessage>(this);
        if (!WeakReferenceMessenger.Default.IsRegistered<CreateWidgetRequestMessage>(this))
            WeakReferenceMessenger.Default.Register<CreateWidgetRequestMessage>(this);
        ShowTemplateGalleryOnFirstRun();

        return Task.CompletedTask;
    }

    /// <summary>처음 실행이면 템플릿 갤러리를 띄운다 (한 번만).</summary>
    private async void ShowTemplateGalleryOnFirstRun()
    {
        var appStateService = _services.GetRequiredService<IAppStateService>();
        var preferences = appStateService.GetAppPreferenceState();
        if (preferences.ShowTemplateGallery != true)
            return;

        preferences.ShowTemplateGallery = false;
        appStateService.Flush();

        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<TemplateGalleryView>(true);
    }

    /// <summary>
    /// 위젯(예: 리스트 위젯의 "버튼 위젯으로 만들기")이나 데이터소스 화면이 요청한 위젯을 만든다.
    /// 보낸 위젯이 있는 워크플로에 넣고, 없으면 지금 선택된 워크플로에 넣는다.
    /// </summary>
    public void Receive(CreateWidgetRequestMessage message)
    {
        if (_services == null)
            return;

        var workflow = (message.SourceWidgetId is Guid sourceId
                ? Projects?.SelectMany(p => p.Workflows).FirstOrDefault(w => w.Widgets.Any(widget => widget.WidgetId == sourceId))
                : null)
            ?? SelectedProject?.SelectedWorkflow;
        if (workflow == null)
            return;

        var packageService = _services.GetRequiredService<IPackageService>();
        var context = packageService.CreateWidgetContext(message.WidgetContextTypeName);
        if (context?.State == null)
            return;

        if (message.CustomSettings != null)
            context.State.CustomSettings = message.CustomSettings;
        if (!string.IsNullOrWhiteSpace(message.Title))
            context.State.CoreSettings.Title = message.Title;
        context.ApplyState(context.State);
        context.EditMode = workflow.EditMode;
        workflow.AddWidget(context);
    }

    /// <summary>템플릿 갤러리(또는 다른 곳)가 보낸 레이아웃을 지금 화면과 상태에 적용한다.</summary>
    public void Receive(ApplyLayoutMessage message)
        => message.Reply(ApplyLayoutAsync(message.Result, message.Mode));

    /// <summary>
    /// 레이아웃 변환 결과를 적용한다.
    /// Replace: 지금 프로젝트 컨텍스트를 먼저 정리한다 (Destroy 가 상태에서도 지우므로, 상태에 새 것을 넣기 전에 해야 한다).
    /// Merge: 기존 프로젝트는 그대로 두고 새 프로젝트만 만든다.
    /// </summary>
    public async Task<bool> ApplyLayoutAsync(LayoutImportResult result, LayoutImportMode mode)
    {
        if (_services == null || result.HasErrors)
            return false;

        var appStateService = _services.GetRequiredService<IAppStateService>();
        if (mode == LayoutImportMode.Replace)
        {
            foreach (var projectContext in Projects)
                projectContext.Destroy();
            Projects.Clear();
        }

        result.ApplyTo(appStateService.GetAppDashboardState(), mode);
        await appStateService.FlushAsync();

        ProjectContext? first = null;
        foreach (var projectState in result.Projects)
        {
            var projectContext = CreateProjectContext(projectState);
            Projects.Add(projectContext);
            first ??= projectContext;
        }
        if (first != null)
            SelectedProject = first;
        return true;
    }

    private ProjectContext CreateProjectContext(ProjectState projectState)
    {
        var projectContext = _services.GetRequiredService<ProjectContext>();
        projectContext.Name = projectState.CoreSettings.Name;
        projectContext.EditMode = EditMode;
        projectContext.UpdateProject(projectState);
        if (projectState.SelectedWorkflowId != null)
        {
            projectContext.SelectedWorkflow = projectContext.Workflows.FirstOrDefault(context => context.WorkflowId == projectState.SelectedWorkflowId);
        }
        return projectContext;
    }

    private void UpdateDashboard()
    {
        foreach (var projectContext in Projects)
        {
            projectContext.Destroy();
        }
        Projects.Clear();

        var packageService = _services.GetService<IPackageService>();
        var appStateService = _services.GetService<IAppStateService>();
        var dashboardState = appStateService.GetAppDashboardState();

        foreach (var projectState in dashboardState.Projects)
        {
            Projects.Add(CreateProjectContext(projectState));
        }
        if (dashboardState.SelectedProjectId != null)
        {
            SelectedProject = Projects.FirstOrDefault(context => context.ProjectId == dashboardState.SelectedProjectId);
        }
        if (SelectedProject == null)
        { 
            SelectedProject = Projects.FirstOrDefault();
        }

        foreach (var projectContext in Projects)
        {
            if (!appStateService.TryGetProject(projectContext.ProjectId, out var projectState))
            {
                // TODO:
                // Change Exception Type
                throw new Exception();
            }
            if (projectState.SelectedWorkflowId != null)
            {
                projectContext.SelectedWorkflow = projectContext.Workflows.FirstOrDefault(context => context.WorkflowId == projectState.SelectedWorkflowId);
            }
        }
    }

    private void UpdateAvailableWidgets()
    {
        AddWidgetMenuItemViewModels.Clear();
        AddWidgetMenuItemViewModels.Add(new MenuItemViewModel()
        {
            Header = "Add Widget",
            MenuItems = new ObservableCollection<MenuItemViewModel>(),
        });

        IPackageService packageService = _services.GetService<IPackageService>();
        foreach (var info in packageService.GetAvailableWidgets())
        {
            var fullMenuHeader = info.MenuPath;
            if (string.IsNullOrEmpty(fullMenuHeader))
                continue;

            var splitedMenuHeaders = fullMenuHeader.Split('/');
            if (splitedMenuHeaders.Length <= 0)
                continue;

            var parentMenuCollection = AddWidgetMenuItemViewModels.First().MenuItems;

            for (int i = 0; i < splitedMenuHeaders.Length; i++)
            {
                if (i == splitedMenuHeaders.Length - 1)
                {
                    parentMenuCollection.Add(new MenuItemViewModel()
                    {
                        Header = splitedMenuHeaders[i],
                        Command = new RelayCommand(() => AddWidget(info), () => true),
                    });
                }
                else
                {
                    var parentMenu = parentMenuCollection.FirstOrDefault(item => item.Header == splitedMenuHeaders[i]);
                    if (parentMenu == null)
                    {
                        parentMenu = new MenuItemViewModel() { Header = splitedMenuHeaders[i] };
                        parentMenu.MenuItems = new ObservableCollection<MenuItemViewModel>();
                        parentMenuCollection.Add(parentMenu);
                    };
                    parentMenuCollection = parentMenu.MenuItems;
                }
            }

        }
    }

    #endregion Public Methods
}

