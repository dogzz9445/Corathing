using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Corathing.Contracts.Messages;
using Corathing.Contracts.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Contracts.DataContexts;

public partial class DataSourceSelector<T> :
    ObservableRecipient
    where T : DataSourceContext
{
    private readonly IServiceProvider _services;
    [ObservableProperty]
    private ObservableCollection<T> _dataSourceContexts;

    [ObservableProperty]
    private T? _selectedDataSourceContext;

    // TODO:
    // Default localizaed Select hint string
    [ObservableProperty]
    private string? _hintSelectionText;

    private readonly bool _selectDefaultCreateIfEmpty;

    public DataSourceSelector(
        IServiceProvider services,
        Guid? guid = null,
        bool selectDefaultCreateIfEmpty = false)
    {
        _services = services;
        DataSourceContexts = new ObservableCollection<T>();
        HintSelectionText = "Default DataSource";
        _selectDefaultCreateIfEmpty = selectDefaultCreateIfEmpty;

        var dataSourceService = _services.GetService<IDataSourceService>();

        DataSourceContexts = new ObservableCollection<T>(
            dataSourceService.GetAllDataSourceContexts<T>()
        );

        Select(guid);

        // 변경 알림은 구체 타입 이름을 토큰으로 온다. T 가 기반 타입(LiveDataSourceContext 등)이면
        // 등록된 하위 타입마다 따로 받는다.
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        if (!typeof(T).IsAbstract && !string.IsNullOrEmpty(typeof(T).FullName))
            tokens.Add(typeof(T).FullName!);
        var packageService = _services.GetService<IPackageService>();
        if (packageService != null)
        {
            foreach (var info in packageService.GetAvailableDataSources())
            {
                if (info.DataSourceType != null && typeof(T).IsAssignableFrom(info.DataSourceType)
                    && !string.IsNullOrEmpty(info.DataSourceType.FullName))
                    tokens.Add(info.DataSourceType.FullName);
            }
        }
        foreach (var token in tokens)
        {
            WeakReferenceMessenger.Default?.Register<DataSourceStateChangedMessage, string>(
                this,
                token,
                OnDataSourceStateChanged);
        }
    }

    /// <summary>
    /// <typeparamref name="T"/> 가 기반 타입일 때 설정 화면을 어느 구체 타입으로 열지. 기본은 선택된 것의 타입.
    /// </summary>
    protected virtual Type? GetSettingsDataSourceType()
        => SelectedDataSourceContext?.GetType() ?? (typeof(T).IsAbstract ? null : typeof(T));

    [RelayCommand]
    public void OpenDataSourceSettings()
    {
        var navigationService = _services.GetRequiredService<INavigationDialogService>();
        var type = GetSettingsDataSourceType();
        if (type == null)
            return;
        navigationService.NavigateDataSourceSettings(type, SelectedDataSourceContext).Wait();
    }

    private void OnDataSourceStateChanged(object recipient, DataSourceStateChangedMessage message)
    {
        if (message.ChangedType == EntityStateChangedType.Added)
        {
            if (message.Value is T context)
            {
                DataSourceContexts.Add(context);
            }
        }
        else if (message.ChangedType == EntityStateChangedType.Removed)
        {
            if (SelectedDataSourceContext == message.Value)
                SelectedDataSourceContext = null;

            if (message.Value is T context)
            {
                DataSourceContexts.Remove(context);
            }
        }
        else if (message.ChangedType == EntityStateChangedType.Selected)
        {
            Select(message.Value.DataSourceId);
        }
    }

    public void Select(Guid? guid)
    {
        if (guid != null)
        {
            SelectedDataSourceContext = DataSourceContexts.FirstOrDefault(c => c.DataSourceId == guid);
        }

        if (SelectedDataSourceContext == null && _selectDefaultCreateIfEmpty)
        {
            var dataSourceService = _services.GetRequiredService<IDataSourceService>();

            if (DataSourceContexts.Count == 0)
            {
                var dataContext = dataSourceService.CreateDataSourceContext<T>();

                DataSourceContexts.Add(dataContext);
            }
            SelectedDataSourceContext = DataSourceContexts.FirstOrDefault();
        }
    }
}
