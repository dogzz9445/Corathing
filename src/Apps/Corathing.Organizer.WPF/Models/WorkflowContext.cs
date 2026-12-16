using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Effects;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Services;
using Corathing.Dashboards.WPF.Controls;
using Corathing.Organizer.WPF.Controls;
using Corathing.Organizer.WPF.Extensions;
using Corathing.Organizer.WPF.Views;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Organizer.WPF.Models;

/// <summary>
/// Represents the type of configuration for a Dashboard. New meaning a new one is being generated, and
/// existing when the dashboard already exists
/// </summary>
public enum DashboardConfigurationType
{
    /// <summary>
    /// New dashboard being generated
    /// </summary>
    New,

    /// <summary>
    /// Existing dashboard being configured
    /// </summary>
    Existing
}
/// <summary>
/// Represents a dashboard model containing widgets and a title
/// Implements the <see cref="Infrastructure.ViewModelBase" />
/// </summary>
/// <seealso cref="Infrastructure.ViewModelBase" />
public partial class WorkflowContext : ObservableObject
{
    #region Readonly properties
    private IServiceProvider _services;

    #endregion

    public Guid WorkflowId { get; set; }
    public WorkflowState WorkflowState { get; set; }

    #region Public Properties
    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    /// <value>The title.</value>
    [ObservableProperty]
    private string _name = "My Workflow";

    [DefaultValue(false)]
    [ObservableProperty]
    private bool? _isPlaceholder;

    [DefaultValue(false)]
    [ObservableProperty]
    private bool? _editMode;

    /// <summary>
    /// Gets or sets the widgets.
    /// </summary>
    /// <value>The widgets.</value>
    [ObservableProperty]
    private ObservableCollection<WidgetContext> _widgets;

    public WorkflowContext(IServiceProvider services)
    {
        _services = services;
        Widgets = new ObservableCollection<WidgetContext>();
    }

    public void UpdateWorkflow(WorkflowState workflowState)
    {
        var packageService = _services.GetService<IPackageService>();
        var appStateService = _services.GetService<IAppStateService>();

        Name = workflowState.CoreSettings.Name;
        WorkflowId = workflowState.Id;
        foreach (var widgetStateId in workflowState.WidgetIds)
        {
            if (!appStateService.TryGetWidget(widgetStateId, out var widgetState))
            {
                Debug.WriteLine($"[Workflow {workflowState.Id}] widget {widgetStateId} is missing in the state file; skipped.");
                continue;
            }

            // 위젯 패키지가 없거나(플러그인 제거, 예: 예전에 쓰던 Monaco 위젯) 타입 이름이 바뀐 경우
            // 앱 전체가 죽지 않도록 건너뛴다. 상태는 파일에 그대로 남아 패키지가 돌아오면 다시 보인다.
            var widgetContext = packageService.CreateWidgetContext(widgetState.CoreSettings?.TypeName, widgetState);
            if (widgetContext == null)
            {
                Debug.WriteLine($"[Workflow {workflowState.Id}] widget type '{widgetState.CoreSettings?.TypeName}' is not loaded; skipped.");
                continue;
            }
            widgetContext.EditMode = EditMode;
            appStateService.UpdateWidget(widgetContext.State);
            Widgets.Add(widgetContext);
        }
    }

    [RelayCommand]
    public void AddWidget(ICoraWidgetInfo widgetInfo)
    {
        var packageService = _services.GetService<IPackageService>();
        var context = packageService.CreateWidgetContext(widgetInfo.WidgetContextType.FullName);
        AddWidget(context);
    }

    public void AddWidget(WidgetContext context)
    {
        var appState = _services.GetService<IAppStateService>();

        if (!appState.TryGetWorkflow(WorkflowId, out var workflowState))
        {
            // TODO:
            // Change Exception Type
            throw new Exception();
        }

        appState.UpdateWidget(context.State);
        workflowState.WidgetIds.Add(context.WidgetId);
        appState.UpdateWorkflow(workflowState);
        Widgets.Add(context);
    }

    public void Destroy()
    {
        var appState = _services.GetService<IAppStateService>();

        foreach (var widget in Widgets)
        {
            widget.Destroy();
        }

        appState.RemoveWorkflow(WorkflowId);
    }

    /// <summary>
    /// Gets the command remove widget.
    /// </summary>
    /// <value>The command remove widget.</value>
    [RelayCommand]
    public void RemoveWidget(WidgetHost widget)
    {
        if (widget.DataContext is not WidgetContext widgetContext)
        {
            // TODO:
            // Change Exception Type
            throw new Exception();
        }
        Widgets.Remove(widgetContext);
        widgetContext.Destroy();

        var appState = _services.GetService<IAppStateService>();
        if (!appState.TryGetWorkflow(WorkflowId, out var workflowState))
        {
            // TODO:
            // Change Exception Type
            throw new Exception();
        }
        workflowState.WidgetIds.Remove(widget.Id);
        appState.UpdateWorkflow(workflowState);
    }

    [RelayCommand]
    public async Task ConfigureWidget(WidgetHost widget)
    {
        var widgetHost = widget;
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        await navigationService.Navigate<WidgetSettingsView>(widgetHost);
    }

    [RelayCommand]
    public void LayoutChanged(DashboardHost host)
    {
        var appState = _services.GetService<IAppStateService>();
        if (WorkflowId != null && appState.TryGetWorkflow(WorkflowId, out var workflowState))
        {
            appState.UpdateWorkflow(workflowState);
        }
    }

    protected override void OnPropertyChanging(PropertyChangingEventArgs e)
    {
        base.OnPropertyChanging(e);

        var appState = _services.GetService<IAppStateService>();
        //appState.UpdateWorkflow();
    }


    #endregion Public Properties
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.PropertyName == nameof(EditMode))
        { 
            foreach (var widgetContext in Widgets)
            {
                widgetContext.EditMode = EditMode;
            }
        }
        else if (e.PropertyName == nameof(Name))
        {
            var appState = _services.GetService<IAppStateService>();
            if (WorkflowId != null && appState.TryGetWorkflow(WorkflowId, out var workflowState))
            {
                workflowState.CoreSettings.Name = Name;
                appState.UpdateWorkflow(workflowState);
            }
        }
    }
}
