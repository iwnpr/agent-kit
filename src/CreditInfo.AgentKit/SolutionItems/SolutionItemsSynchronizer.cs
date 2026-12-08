using CreditInfo.AgentKit.Content;

namespace CreditInfo.AgentKit.SolutionItems;

internal static class SolutionItemsSynchronizer
{
    public static IReadOnlyList<string> ExpectedPaths(Plan plan, KitContent content, IEnumerable<string> keepFolders)
    {
        var paths = new SortedSet<string>(StringComparer.Ordinal)
        {
            "AGENTS.md",
            Common.ToolManifestPath,
            Common.LockPath,
        };
        paths.UnionWith(plan.Managed.Keys);
        paths.UnionWith(content.Paths("scaffold/"));
        paths.UnionWith(keepFolders.Select(folder => $"{folder}/.gitkeep"));
        return paths.ToList();
    }

    public static SolutionItemsChange? Prepare(string root, IReadOnlyCollection<string> expected,
        IReadOnlyCollection<string> obsolete, bool willWrite)
    {
        var solutions = Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly)
            .Where(path => path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ||
                           path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();
        if (solutions.Count == 0)
        {
            return null;
        }

        if (solutions.Count > 1)
        {
            throw new InvalidDataException(
                $"В корне проекта найдено несколько решений: {string.Join(", ", solutions.Select(Path.GetFileName))}. " +
                "Автоматический выбор запрещён; оставьте одно решение в корне проекта.");
        }

        var path = solutions[0];
        var source = SolutionText.Read(path);
        var change = path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
            ? SlnxSolutionItems.Edit(path, source, expected, obsolete)
            : SlnSolutionItems.Edit(path, source, expected, obsolete);

        if (willWrite && change.HasChanges)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        }

        return change;
    }
}
