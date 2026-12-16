using System.Diagnostics;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;

namespace Corathing.Widgets.Basics.DataSources.Variables;

/// <summary>
/// 사용자가 정한 변수(참거짓/숫자/글자)를 들고 있다가 위젯이 읽고 바꾸게 한다. 바뀐 값은 저장되어 재시작해도 남는다.
/// 토글 위젯 하나로 켜고, 값 타일 여러 개로 보는 식의 "조작 + 보기" 를 바깥 장치 없이 할 수 있다.
/// <para>
/// 포인트: 변수마다 하나 (id = 변수 id, 모두 쓸 수 있음).
/// 액션: <c>set</c> (point, value), <c>toggle</c> (point; 참거짓 변수만).
/// </para>
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(VariablesDataSourceContext),
    optionType: typeof(VariablesDataSourceOption),
    settingsContextType: typeof(VariablesDataSourceOptionContext),
    name: "Variables",
    description: "Values you define and change from widgets (switches, numbers, text).",
    defaultTitle: "Variables"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "Variables")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "변수")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "Variables")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "사용자 변수")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Values you define and change from widgets (switches, numbers, text).")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "직접 정하고 위젯에서 바꾸는 값 (스위치, 숫자, 글자).")]
public class VariablesDataSourceContext : LiveDataSourceContext
{
    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(LiveActions.Set, "Set", "Change a variable.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "Variable id.", Required: true),
            new LiveActionParameter(LiveActions.ValueArgument, "New value: true/false, a number or text.", Required: true),
        ]),
        new(LiveActions.Toggle, "Toggle", "Flip a true/false variable.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "Variable id.", Required: true),
        ]),
    ];

    private List<VariableDefinition> _variables = new();

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    /// <summary>
    /// 옵션에서 빠진 정의(id 형식, 중복)의 이유. 설정 화면에 보여준다.
    /// </summary>
    public IReadOnlyList<string> Problems { get; private set; } = [];

    public override void OnStateChanged(DataSourceState state)
    {
        var option = state.CustomSettigns as VariablesDataSourceOption ?? new VariablesDataSourceOption();
        var problems = new List<string>();
        _variables = VariableValues.Valid(option.Variables, problems);
        Problems = problems;
        foreach (var problem in problems)
            Debug.WriteLine($"[Variables] {Name}: {problem}");

        Hub.SetPoints(_variables.Select(VariableValues.ToPoint));
        PublishAll();
    }

    protected override void OnStartLive() => PublishAll();

    protected override Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var id = arguments[LiveActions.PointArgument].Trim();
        var variable = _variables.FirstOrDefault(v => v.Id == id);
        if (variable == null)
        {
            return Task.FromResult(LiveActionResult.Fail(
                $"no variable '{id}'. Variables: {string.Join(", ", _variables.Select(v => v.Id))}"));
        }

        string text;
        if (action.Id == LiveActions.Toggle)
        {
            if (variable.Kind != LiveValueKind.Boolean)
                return Task.FromResult(LiveActionResult.Fail($"'{id}' is a {variable.Kind} variable; toggle needs Boolean"));
            var current = VariableValues.ToLiveValue(variable, DateTimeOffset.Now).Boolean ?? false;
            text = current ? "false" : "true";
        }
        else
        {
            text = arguments[LiveActions.ValueArgument];
        }

        if (!VariableValues.TryParse(variable, text, out var value, out var error))
            return Task.FromResult(LiveActionResult.Fail(error!));

        // 정의 객체는 상태(옵션)의 것과 같으므로 값을 바꾸고 저장하면 파일에 남는다.
        variable.Value = value;
        SaveState();
        var published = VariableValues.ToLiveValue(variable, DateTimeOffset.Now);
        Hub.Publish(variable.Id, published);
        return Task.FromResult(LiveActionResult.Ok($"{id} = {LiveValueFormatter.Format(published, variable.Unit)}"));
    }

    private void PublishAll()
    {
        var now = DateTimeOffset.Now;
        Hub.Publish(_variables.Select(v => new LivePointUpdate(v.Id, VariableValues.ToLiveValue(v, now))).ToList());
    }
}
