using System.Text;
using CreditInfo.AgentKit.Content;

namespace CreditInfo.AgentKit.Rendering;

internal static class AgentsMd
{
    public const string EndMarker = "<!-- agent-kit:end -->";
    private const string BeginPrefix = "<!-- agent-kit:begin";

    public static string BeginMarker(string version) => $"{BeginPrefix} {version} -->";

    public static string RenderBlock(KitContent content, string version)
    {
        var body = Common.NormalizeNewlines(content.ReadText("agents-md/managed.md")).TrimEnd('\n');
        return $"{BeginMarker(version)}\n{body}\n{EndMarker}";
    }

    public static string RenderRouting(IReadOnlyDictionary<string, byte[]> managed)
    {
        var rows = new List<(string Path, string When)>();
        foreach (var (path, data) in managed)
        {
            if (!IsRouted(path))
            {
                continue;
            }

            var header = Common.ReadHeader(Common.Utf8.GetString(data));
            if (!header.TryGetValue("when", out var when) || string.IsNullOrWhiteSpace(when))
            {
                throw new InvalidDataException($"В заголовке {path} нет поля when");
            }

            rows.Add((path, when));
        }

        rows.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        var sb = new StringBuilder();
        sb.Append("# Когда что читать\n\n| Когда | Файл |\n|---|---|");
        foreach (var (path, when) in rows)
        {
            sb.Append($"\n| {when.Replace("|", "\\|", StringComparison.Ordinal)} | `{path}` |");
        }

        return sb.Append('\n').ToString();
    }

    private static bool IsRouted(string path)
    {
        var parts = path.Split('/');
        if (parts.Length < 3 || parts[0] != ".agents")
        {
            return false;
        }

        return parts[1] switch
        {
            "articles" => parts.Length == 4 && path.EndsWith(".md", StringComparison.Ordinal),
            "rules" => parts.Length == 3 && path.EndsWith(".md", StringComparison.Ordinal),
            "skills" => parts.Length == 4 && parts[3] == "SKILL.md",
            _ => false,
        };
    }

    /// <summary>Находит блок в файле: от маркера begin до маркера end включительно.</summary>
    public static bool TryFindBlock(string text, out int start, out int length)
    {
        start = text.IndexOf(BeginPrefix, StringComparison.Ordinal);
        length = 0;
        if (start < 0)
        {
            return false;
        }

        var end = text.IndexOf(EndMarker, start, StringComparison.Ordinal);
        if (end < 0)
        {
            return false;
        }

        length = end + EndMarker.Length - start;
        return true;
    }

    public static string? ExtractBlock(string text) =>
        TryFindBlock(Common.NormalizeNewlines(text), out var s, out var l) ? Common.NormalizeNewlines(text).Substring(s, l) : null;

    /// <summary>Собирает AGENTS.md: новый блок + проектная часть (существующая или заготовка).</summary>
    public static string Compose(string block, string? existing, KitContent content)
    {
        if (existing is null)
        {
            var project = Common.NormalizeNewlines(content.ReadText("agents-md/project.md")).TrimEnd('\n');
            return $"{block}\n\n{project}\n";
        }

        var text = Common.NormalizeNewlines(existing);
        if (TryFindBlock(text, out var start, out var length))
        {
            return text[..start] + block + text[(start + length)..];
        }

        return $"{block}\n\n{text.TrimStart('\n').TrimEnd('\n')}\n";
    }
}
