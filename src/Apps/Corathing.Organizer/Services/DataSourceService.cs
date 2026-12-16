using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.Messaging;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Messages;
using Corathing.Contracts.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Organizer.Services;

public class DataSourceService(IServiceProvider services) : IDataSourceService
{
    public Dictionary<Guid, DataSourceContext> DataSourceContexts { get; } = new();

    /// <summary>복원을 시도한 저장 상태 Id. (명시적으로 컨텍스트만 뺀 데이터소스가 다시 살아나지 않게)</summary>
    private readonly HashSet<Guid> _restoreAttempted = new();

    /// <summary>
    /// 상태 파일에 저장된 데이터소스를 컨텍스트로 복원한다.
    /// 예전에는 저장만 되고 시작할 때 복원되지 않아서, 위젯이 가리키는 Id 를 못 찾고 매번 빈 데이터소스를 새로 만들었다
    /// (할 일 목록 등이 재시작 후 사라지고, 빈 데이터소스가 파일에 계속 쌓임).
    /// 처음 조회될 때 한 번에 복원한다 (패키지 로드 이후 시점).
    /// </summary>
    private void EnsureRestored()
    {
        List<Contracts.Bases.DataSourceState>? saved;
        try
        {
            saved = services.GetService<IAppStateService>()?.GetAppDashboardState()?.DataSources;
        }
        catch (ArgumentNullException)
        {
            return; // 상태가 아직 로드되지 않음
        }
        if (saved == null || saved.Count == 0)
            return;

        var packageService = services.GetRequiredService<IPackageService>();
        foreach (var state in saved.ToList())
        {
            if (state == null || DataSourceContexts.ContainsKey(state.Id) || !_restoreAttempted.Add(state.Id))
                continue;

            var context = packageService.CreateDataSourceContext(state.CoreSettings?.TypeName, state);
            if (context?.DataSourceId != null)
                DataSourceContexts[context.DataSourceId.Value] = context;
        }
    }

    public T? GetOrFirstOrCreateDataSourceContext<T>(Guid? guid) where T : DataSourceContext
    {
        var dataContext = GetDataSourceContext<T>(guid);
        if (dataContext != null)
            return dataContext;

        return FirstOrCreateDataSourceContext<T>();
    }

    public T? FirstOrCreateDataSourceContext<T>() where T : DataSourceContext
    {
        EnsureRestored();
        // 다른 타입의 데이터소스가 먼저 등록돼 있으면 null 이 반환되던 문제 수정:
        // 요청한 타입 T 중 첫 번째를 찾고, 없으면 새로 만든다.
        var existing = DataSourceContexts.Values.OfType<T>().FirstOrDefault();
        if (existing != null)
            return existing;

        return CreateDataSourceContext<T>();
    }

    public T? CreateDataSourceContext<T>() where T : DataSourceContext
    {
        return CreateDataSourceContext(typeof(T).FullName) as T;
    }

    public DataSourceContext? CreateDataSourceContext(Type type)
    {
        return CreateDataSourceContext(type.FullName);
    }

    public DataSourceContext? CreateDataSourceContext(string? contextFullName)
    {
        var packageService = services.GetRequiredService<IPackageService>();
        var dataContext = packageService.CreateDataSourceContext(contextFullName);
        if (dataContext?.State == null)
            return null;

        var appStateService = services.GetRequiredService<IAppStateService>();
        appStateService.UpdateDataSource(dataContext.State);

        AddDataSourceContext(dataContext);

        WeakReferenceMessenger.Default?.Send(
            new DataSourceStateChangedMessage(EntityStateChangedType.Added, dataContext),
            dataContext.GetType().FullName
            );

        return dataContext;
    }

    public T? GetDataSourceContext<T>(Guid? dataSourceStateId) where T : DataSourceContext
    {
        EnsureRestored();
        if (dataSourceStateId == null)
        {
            return null;
        }
        if (DataSourceContexts.TryGetValue(dataSourceStateId.Value, out var dataSourceContext))
        {
            return dataSourceContext as T;
        }
        return null;
    }

    public void DestroyDataSourceContext(DataSourceContext? dataSourceContext)
    {
        // TODO:
        // 모든 위젯에서 해당 연결 끊기
        //WeakReferenceMessenger.Default.Send(new DataSourceRemovedMessage(context.State.Id));
        if (dataSourceContext?.State == null)
            return;

        var appStateService = services.GetRequiredService<IAppStateService>();
        appStateService.RemoveDataSource(dataSourceContext.State.Id);
        RemoveDataSourceContext(dataSourceContext);

        WeakReferenceMessenger.Default?.Send(
            new DataSourceStateChangedMessage(EntityStateChangedType.Removed, dataSourceContext),
            dataSourceContext.GetType().FullName
            );
    }

    public void DestroyDataSourceContext(Guid? guid)
    {
        var dataContext = GetDataSourceContext<DataSourceContext>(guid);

        DestroyDataSourceContext(dataContext);
    }

    public void AddDataSourceContext(Guid dataSourceStateId, DataSourceContext dataSourceContext)
    {
        DataSourceContexts.Add(dataSourceStateId, dataSourceContext);
    }

    public void AddDataSourceContext(DataSourceContext dataSourceContext)
    {
        if (dataSourceContext.DataSourceId == null)
        {
            throw new InvalidOperationException("DataSourceId is null");
        }
        DataSourceContexts.Add(dataSourceContext.DataSourceId.Value, dataSourceContext);
    }

    public void RemoveAllDataSourceContexts<T>()
    {
        var removedList = new List<Guid>();
        removedList.AddRange(DataSourceContexts.Where(x => x.Value is T).Select(pair => pair.Key));
        foreach (var removed in removedList)
        {
            DataSourceContexts.Remove(removed);
        }
    }

    public void RemoveDataSourceContext<T>(T dataSourceContext) where T : DataSourceContext
    {
        if (dataSourceContext.DataSourceId != null)
        {
            DataSourceContexts.Remove(dataSourceContext.DataSourceId.Value);
        }
    }

    public IEnumerable<DataSourceContext> GetAllDataSourceContexts(Type? dataSourceContext)
    {
        EnsureRestored();
        if (dataSourceContext == null)
        {
            return DataSourceContexts.Values;
        }
        return DataSourceContexts.Values.Where(x => x.GetType() == dataSourceContext);
    }

    public IEnumerable<T> GetAllDataSourceContexts<T>()
    {
        EnsureRestored();
        return DataSourceContexts.Values.OfType<T>();
    }

    public IEnumerable<T> GetDataSourceContexts<T>()
    {
        EnsureRestored();
        return DataSourceContexts.Values.OfType<T>();
    }
}
