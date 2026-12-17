using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

using Corathing.Contracts.Bases;

namespace Corathing.Contracts.Utils.Exetensions;

public static class WidgetStateExtension
{
    /// <summary>
    /// 새 Id 를 가진 독립적인 복사본을 만든다.
    /// CoreSettings / PackageReference / CustomSettings 를 모두 깊은 복사하므로
    /// 복사본을 수정해도 원본에 영향이 없다.
    /// CustomSettings 안의 DataSource Id 같은 참조는 그대로 유지된다 (같은 데이터소스를 공유).
    /// </summary>
    public static WidgetState CloneAsNew(this WidgetState source, Guid? newId = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        var core = source.CoreSettings;
        var package = source.PackageReference;

        return new WidgetState
        {
            Id = newId ?? Guid.NewGuid(),
            PackageReference = package == null ? null! : new PackageReferenceState
            {
                PackageId = package.PackageId,
                PackageTitle = package.PackageTitle,
                AssemblyName = package.AssemblyName,
                AssemblyVersion = package.AssemblyVersion,
            },
            CoreSettings = core == null ? null! : new WidgetCoreState
            {
                TypeName = core.TypeName,
                RowIndex = core.RowIndex,
                ColumnIndex = core.ColumnIndex,
                RowSpan = core.RowSpan,
                ColumnSpan = core.ColumnSpan,
                Title = core.Title,
                Tags = core.Tags,
                VisibleTitle = core.VisibleTitle,
                UseDefaultBackgroundColor = core.UseDefaultBackgroundColor,
                BackgroundColor = core.BackgroundColor,
            },
            CustomSettings = CloneCustomSettings(source.CustomSettings),
        };
    }

    /// <summary>
    /// CustomSettings 깊은 복사.
    /// 디스크에서 막 읽은 상태면 JsonElement, 위젯이 한 번 생성된 뒤면 옵션 POCO 이므로 둘 다 처리한다.
    /// POCO 는 런타임 타입을 유지한 채 JSON 왕복으로 복사한다.
    /// </summary>
    public static object? CloneCustomSettings(object? customSettings)
        => customSettings switch
        {
            null => null,
            JsonElement element => element.Clone(),
            _ => JsonSerializer.Deserialize(
                JsonSerializer.Serialize(customSettings, customSettings.GetType()),
                customSettings.GetType()),
        };

    public static void SetWidgetState(this WidgetState widgetState, WidgetState? state)
    {
        if (state == null)
            return;

        widgetState.Id = state.Id;
    }

    public static void CopyTo(this WidgetState sourceState, WidgetState? targetState, Type? customSettingsType = null)
    {
        if (targetState == null)
            return;

        if (targetState.CoreSettings == null)
            targetState.CoreSettings = new WidgetCoreState();

        targetState.PackageReference = sourceState.PackageReference;

        targetState.CoreSettings.TypeName = sourceState.CoreSettings.TypeName;
        targetState.CoreSettings.RowIndex = sourceState.CoreSettings.RowIndex;
        targetState.CoreSettings.ColumnIndex = sourceState.CoreSettings.ColumnIndex;
        targetState.CoreSettings.RowSpan = sourceState.CoreSettings.RowSpan;
        targetState.CoreSettings.ColumnSpan = sourceState.CoreSettings.ColumnSpan;
        targetState.CoreSettings.Title = sourceState.CoreSettings.Title;
        targetState.CoreSettings.VisibleTitle = sourceState.CoreSettings.VisibleTitle;
        targetState.CoreSettings.UseDefaultBackgroundColor = sourceState.CoreSettings.UseDefaultBackgroundColor;
        targetState.CoreSettings.BackgroundColor = sourceState.CoreSettings.BackgroundColor;

        if (sourceState.CustomSettings != null && customSettingsType != null)
        {
            CopyProperties(sourceState.CustomSettings, targetState.CustomSettings, customSettingsType);
        }
    }

    public static void CopyProperties(object? source, object? destination, Type type)
    {
        if (source == null || destination == null)
            throw new ArgumentNullException("Source or/and Destination objects are null");

        PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (PropertyInfo property in properties)
        {
            if (property.CanRead && property.CanWrite)
            {
                object value = property.GetValue(source);
                property.SetValue(destination, value);
            }
        }
    }
}
