using CreditInfo.AgentKit.Configuration;
using CreditInfo.AgentKit.Content;
using CreditInfo.AgentKit.Rendering;
using CreditInfo.AgentKit.SolutionItems;

namespace CreditInfo.AgentKit.Commands;

internal static class UpdateCommand
{
    public static int Run(Options o, KitContent content, TextWriter output)
    {
        var root = o.Path;
        var lockText = Shared.ReadIfExists(root, Common.LockPath);
        var configText = Shared.ReadIfExists(root, Common.ConfigPath);
        if (lockText is null || configText is null)
        {
            output.WriteLine("Нет .agents/kit.lock или .agents/config.yaml. Сначала: agent-kit init.");
            return 1;
        }

        var kitLock = KitLock.Parse(lockText);
        var config = KitConfig.Parse(configText);

        if (Shared.Compare(Common.KitVersion, kitLock.Version) < 0)
        {
            output.WriteLine(
                $"Версия инструмента {Common.KitVersion} старше установленной в проекте {kitLock.Version}. Обновите инструмент: dotnet tool update CreditInfo.AgentKit.");
            return 1;
        }

        var edited = kitLock.Files
            .Where(f => File.Exists(Common.FullPath(root, f.Key)) &&
                        Common.ContentSha256(File.ReadAllBytes(Common.FullPath(root, f.Key))) != f.Value)
            .Select(f => f.Key).ToList();
        if (edited.Count > 0 && !o.Force)
        {
            output.WriteLine(
                "Файлы набора правили руками, update их перезапишет. Перенесите правки в репозиторий набора или запустите с --force:");
            edited.ForEach(e => output.WriteLine($"  {e}"));
            return 1;
        }

        var plan = Plan.Build(content, config.Profile, Common.KitVersion);
        var obsolete = kitLock.Files.Keys.Where(path => !plan.Managed.ContainsKey(path)).ToList();
        SolutionItemsChange? solution;
        try
        {
            solution = SolutionItemsSynchronizer.Prepare(root,
                SolutionItemsSynchronizer.ExpectedPaths(plan, content, InitCommand.KeepFolders), obsolete, !o.DryRun);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            output.WriteLine($"Ошибка: {e.Message}");
            return 1;
        }

        if (solution is null)
        {
            output.WriteLine("ПРЕДУПРЕЖДЕНИЕ: в корне проекта не найден файл .slnx или .sln. Solution Items не обновляются.");
        }

        var log = new List<string>();

        foreach (var (path, data) in plan.Managed)
        {
            var full = Common.FullPath(root, path);
            var status = !File.Exists(full) ? "добавлен"
                : Common.ContentSha256(File.ReadAllBytes(full)) != Common.ContentSha256(data) ? "обновлён" : null;
            if (status is null)
            {
                continue;
            }

            log.Add($"  {path} - {status}");
            if (!o.DryRun)
            {
                Common.WriteFile(root, path, data);
            }
        }

        foreach (var path in obsolete)
        {
            var full = Common.FullPath(root, path);
            if (!File.Exists(full))
            {
                continue;
            }

            log.Add($"  {path} - удалён из набора");
            if (!o.DryRun)
            {
                File.Delete(full);
            }
        }

        var existing = Shared.ReadIfExists(root, "AGENTS.md");
        var agents = Common.NormalizeNewlines(AgentsMd.Compose(plan.AgentsBlock, existing, content));
        if (existing is null || Common.NormalizeNewlines(existing) != agents)
        {
            log.Add("  AGENTS.md - блок набора обновлён");
            if (!o.DryRun)
            {
                Common.WriteFile(root, "AGENTS.md", Common.Text(agents));
            }
        }

        if (!o.DryRun)
        {
            Shared.Pin(root, Common.KitVersion);
            var newLock = new KitLock
            {
                Version = Common.KitVersion,
                Profile = config.Profile,
                AgentsBlockSha256 = Common.Sha256(plan.AgentsBlock),
            };
            foreach (var (path, data) in plan.Managed)
            {
                newLock.Files[path] = Common.ContentSha256(data);
            }

            Common.WriteFile(root, Common.LockPath, Common.Text(newLock.ToJson()));
        }

        if (solution is not null)
        {
            foreach (var path in solution.Added)
            {
                log.Add($"  {solution.FileName} - Solution Items: добавлена ссылка {path}");
            }

            foreach (var path in solution.Removed)
            {
                log.Add($"  {solution.FileName} - Solution Items: удалена ссылка {path}");
            }

            if (!o.DryRun)
            {
                solution.Apply();
            }
        }

        output.WriteLine(o.DryRun
            ? "Пробный запуск, ничего не записано:"
            : $"Набор обновлён до {Common.KitVersion} (было {kitLock.Version}).");
        if (log.Count == 0)
        {
            output.WriteLine("  изменений нет");
        }

        log.ForEach(output.WriteLine);
        return 0;
    }
}
