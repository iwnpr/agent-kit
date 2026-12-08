using CreditInfo.AgentKit.Configuration;
using CreditInfo.AgentKit.Content;
using CreditInfo.AgentKit.Rendering;

namespace CreditInfo.AgentKit;

/// <summary>Что набор должен положить в проект: управляемые файлы и блок AGENTS.md.</summary>
internal sealed class Plan
{
    public SortedDictionary<string, byte[]> Managed { get; init; } = new(StringComparer.Ordinal);
    public string AgentsBlock { get; init; } = "";
    public ProfileDefinition Profile { get; init; } = null!;

    public static IReadOnlyList<string> Profiles(KitContent content) =>
        content.Paths("profiles/")
            .Where(p => p.EndsWith("/profile.yaml", StringComparison.Ordinal) && p.Count(c => c == '/') == 1)
            .Select(p => p[..p.IndexOf('/', StringComparison.Ordinal)])
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

    public static ProfileDefinition LoadProfile(KitContent content, string profile)
    {
        var path = $"profiles/{profile}/profile.yaml";
        if (!content.Exists(path))
        {
            throw new ArgumentException(
                $"Неизвестный профиль: {profile}. Допустимы: {string.Join(", ", Profiles(content))}");
        }

        return ProfileDefinition.Parse(content.ReadText(path));
    }

    public static Plan Build(KitContent content, string profile, string version)
    {
        var definition = LoadProfile(content, profile);
        var managed = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var path in content.Paths("base/"))
        {
            if (definition.Exclude.Any(pattern => Common.GlobMatch(pattern, path)))
            {
                continue;
            }

            managed[path] = content.Read($"base/{path}");
        }

        var overlayPrefix = $"profiles/{profile}/";
        foreach (var path in content.Paths(overlayPrefix))
        {
            if (path == "profile.yaml")
            {
                continue;
            }

            managed[path] = content.Read(overlayPrefix + path);
        }

        managed[".agents/routing.md"] = Common.Text(AgentsMd.RenderRouting(managed));
        var block = AgentsMd.RenderBlock(content, version);
        return new Plan { Managed = managed, AgentsBlock = block, Profile = definition };
    }

    public static List<string> ReadMasks(string? text) =>
        text is null ? [] : Common.NormalizeNewlines(text).Split('\n').ToList();
}
