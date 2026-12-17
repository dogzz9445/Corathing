namespace Corathing.Contracts.Utils.Manifests;

/// <summary>템플릿 폴더에서 읽은 템플릿 하나 (아직 자리표시자를 채우지 않은 원문).</summary>
public sealed class LayoutTemplateEntry
{
    public required string FilePath { get; init; }

    public required string Content { get; init; }

    public required LayoutManifestFormat Format { get; init; }

    /// <summary>템플릿 정보. 파일에 <c>template:</c> 블록이 없으면 파일 이름으로 만든다.</summary>
    public required LayoutTemplateInfo Info { get; init; }

    /// <summary>파일에 <c>template:</c> 블록이 있었는지. 없으면 자리표시자를 채우지 않는 일반 매니페스트다.</summary>
    public required bool IsTemplate { get; init; }

    /// <summary>나중 폴더(사용자 폴더)에서 왔는지.</summary>
    public required bool IsUserTemplate { get; init; }

    public string Id => Info.Id ?? Path.GetFileNameWithoutExtension(FilePath);

    /// <summary>이 PC 와 언어로 채운 매니페스트. 빠진 항목은 경고로 <paramref name="diagnostics"/> 에 남는다.</summary>
    public LayoutManifest? Instantiate(LayoutTemplateOptions options, List<LayoutDiagnostic> diagnostics)
        => LayoutManifestSerializer.Read(Content, Format, diagnostics, options);
}

/// <summary>
/// 템플릿 폴더들을 읽어 갤러리 목록을 만든다. 앞 폴더 = 앱에 딸린 템플릿, 뒤 폴더 = 사용자 템플릿.
/// 같은 id 는 뒤 폴더가 이긴다 (사용자가 기본 템플릿을 고쳐 쓸 수 있게).
/// 템플릿은 매니페스트 파일(.yaml/.yml/.json) 그대로다 — AI 가 새 템플릿을 만들 때도 폴더에 파일만 넣으면 된다.
/// </summary>
public static class LayoutTemplateLibrary
{
    public const string FolderName = "Templates";

    private static readonly string[] Extensions = [".yaml", ".yml", ".json"];

    /// <param name="folders">앞에서부터 우선순위가 낮다. 없는 폴더는 건너뛴다.</param>
    /// <param name="problems">읽지 못한 파일. 갤러리에 나오지 않는다.</param>
    public static IReadOnlyList<LayoutTemplateEntry> Load(IEnumerable<string> folders, List<LayoutDiagnostic>? problems = null)
    {
        var byId = new Dictionary<string, LayoutTemplateEntry>(StringComparer.OrdinalIgnoreCase);
        var folderList = folders.Where(f => !string.IsNullOrEmpty(f))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (int i = 0; i < folderList.Count; i++)
        {
            if (!Directory.Exists(folderList[i]))
                continue;

            var files = Directory.EnumerateFiles(folderList[i])
                .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Order(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var entry = TryRead(file, isUserTemplate: i > 0, problems);
                if (entry != null)
                    byId[entry.Id] = entry;
            }
        }

        return byId.Values
            .OrderBy(e => e.Info.Order ?? int.MaxValue)
            .ThenBy(e => e.Info.Name ?? e.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static LayoutTemplateEntry? TryRead(string file, bool isUserTemplate = false, List<LayoutDiagnostic>? problems = null)
    {
        string content;
        try
        {
            content = File.ReadAllText(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problems?.Add(new(LayoutDiagnosticSeverity.Error, Path.GetFileName(file), e.Message));
            return null;
        }

        var format = LayoutManifestSerializer.DetectFormat(file, content);
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = LayoutManifestSerializer.Read(content, format, diagnostics);
        if (manifest == null)
        {
            problems?.AddRange(diagnostics.Select(d => d with { Path = $"{Path.GetFileName(file)}: {d.Path}" }));
            return null;
        }

        var info = manifest.Template ?? new LayoutTemplateInfo();
        info.Id ??= Path.GetFileNameWithoutExtension(file);
        info.Name ??= Path.GetFileNameWithoutExtension(file);
        return new LayoutTemplateEntry
        {
            FilePath = file,
            Content = content,
            Format = format,
            Info = info,
            IsTemplate = manifest.Template != null,
            IsUserTemplate = isUserTemplate,
        };
    }
}
