namespace Corathing.Widgets.Basics.DataSources.Variables;

public class VariablesDataSourceOption
{
    /// <summary>
    /// 변수 목록. 값은 set/toggle 액션으로 바뀌고 여기에 저장된다 (재시작해도 유지).
    /// </summary>
    public List<VariableDefinition> Variables { get; set; } = new();
}
