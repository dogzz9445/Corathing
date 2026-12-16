using System.Text;

using Corathing.Contracts.Bases;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 변환 결과를 글자 격자로 그린다. 자동 배치 결과를 AI 가 화면 없이 "볼" 수 있게 하려는 것
/// (--validate-layout 출력). 예:
/// <code>
/// Development / Daily  (16 columns, 8 visible rows)
///      0123456789012345
///    0 AAAABBBBBBBBCCCC
///    1 AAAABBBBBBBBCCCC
///    ...
///    A ToDoList "오늘 할 일"  col 0, row 0, 4x6
///    C Opener "Repositories"  col 12, row 0, 4x3 (auto)
/// </code>
/// </summary>
public static class LayoutPreview
{
    private const string Labels = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public static string Render(LayoutImportResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var workflows = result.Workflows.ToDictionary(w => w.Id);
        var widgets = result.Widgets.ToDictionary(w => w.Id);
        var text = new StringBuilder();

        foreach (var project in result.Projects)
        {
            foreach (var workflowId in project.WorkflowIds)
            {
                if (!workflows.TryGetValue(workflowId, out var workflow))
                    continue;
                if (text.Length > 0)
                    text.AppendLine();
                RenderWorkflow(text, result, project, workflow, widgets);
            }
        }
        return text.ToString();
    }

    private static void RenderWorkflow(StringBuilder text, LayoutImportResult result, ProjectState project, WorkflowState workflow,
        Dictionary<Guid, WidgetState> widgets)
    {
        var columns = Math.Max(1, workflow.MaxColumns);
        var visibleRows = Math.Max(1, workflow.VisibleRows);
        var placed = workflow.WidgetIds
            .Where(widgets.ContainsKey)
            .Select(id => widgets[id])
            .ToList();
        var rows = Math.Max(visibleRows, placed.Count == 0 ? 0 : placed.Max(w => w.CoreSettings.RowIndex + w.CoreSettings.RowSpan));

        text.AppendLine($"{project.CoreSettings?.Name} / {workflow.CoreSettings?.Name}  ({columns} columns, {visibleRows} visible rows)");

        var grid = new char[rows, columns];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
                grid[r, c] = '.';

        for (int i = 0; i < placed.Count; i++)
        {
            var core = placed[i].CoreSettings;
            var label = i < Labels.Length ? Labels[i] : '#';
            for (int r = core.RowIndex; r < core.RowIndex + core.RowSpan && r < rows; r++)
                for (int c = core.ColumnIndex; c < core.ColumnIndex + core.ColumnSpan && c < columns; c++)
                    grid[r, c] = grid[r, c] == '.' ? label : '!'; // '!' = 겹침 (검증 오류와 함께 나옴)
        }

        var header = new StringBuilder("     ");
        for (int c = 0; c < columns; c++)
            header.Append((char)('0' + c % 10));
        text.AppendLine(header.ToString());

        for (int r = 0; r < rows; r++)
        {
            if (r == visibleRows)
                text.AppendLine("     " + new string('-', columns) + "  (below: scroll)");
            var line = new StringBuilder($"{r,4} ");
            for (int c = 0; c < columns; c++)
                line.Append(grid[r, c]);
            text.AppendLine(line.ToString());
        }

        for (int i = 0; i < placed.Count; i++)
        {
            var widget = placed[i];
            var core = widget.CoreSettings;
            var label = i < Labels.Length ? Labels[i] : '#';
            var type = result.WidgetTypeKeys.TryGetValue(widget.Id, out var key) ? key : core.TypeName;
            var auto = result.AutoPlacedWidgets.Contains(widget.Id) ? " (auto)" : "";
            text.AppendLine($"   {label} {type} \"{core.Title}\"  col {core.ColumnIndex}, row {core.RowIndex}, {core.ColumnSpan}x{core.RowSpan}{auto}");
        }
    }
}
