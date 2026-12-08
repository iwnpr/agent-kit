using System.Text.RegularExpressions;
using CreditInfo.AgentKit.Configuration;
using CreditInfo.AgentKit.Content;
using CreditInfo.AgentKit.Rendering;
using CreditInfo.AgentKit.SolutionItems;

namespace CreditInfo.AgentKit.Commands;

internal static class InitCommand
{
    internal static readonly string[] KeepFolders = ["docs/specs", "docs/decisions", "docs/reviews", "docs/progress"];

    /// <param name="input">
    /// Источник ответа пользователя на вопрос о перезаписи. null - диалог невозможен
    /// (скрипт, CI): при конфликтах команда отказывается и просит --force.
    /// </param>
    public static int Run(Options o, KitContent content, TextWriter output, TextReader? input = null)
    {
        var root = o.Path;
        if (File.Exists(Common.FullPath(root, Common.LockPath)))
        {
            output.WriteLine("Проект уже инициализирован (есть .agents/kit.lock). Для обновления: agent-kit update.");
            return 1;
        }

        var profile = o.Profile ?? "service";
        var plan = Plan.Build(content, profile, Common.KitVersion);
        SolutionItemsChange? solution;
        try
        {
            solution = SolutionItemsSynchronizer.Prepare(root,
                SolutionItemsSynchronizer.ExpectedPaths(plan, content, KeepFolders), [], !o.DryRun);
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

        var conflicts = plan.Managed
            .Where(f => File.Exists(Common.FullPath(root, f.Key)) &&
                        Common.ContentSha256(File.ReadAllBytes(Common.FullPath(root, f.Key))) !=
                        Common.ContentSha256(f.Value))
            .Select(f => f.Key).ToList();
        if (conflicts.Count > 0 && !o.Force && !o.DryRun && !ConfirmOverwrite(conflicts, output, input))
        {
            return 1;
        }

        var actions = new List<(string Path, string What)>();

        void Write(string path, byte[] data, string what)
        {
            actions.Add((path, what));
            if (!o.DryRun)
            {
                Common.WriteFile(root, path, data);
            }
        }

        // Заготовки проекта: создаются один раз.
        foreach (var path in content.Paths("scaffold/"))
        {
            if (File.Exists(Common.FullPath(root, path)))
            {
                continue;
            }

            var data = content.Read($"scaffold/{path}");
            if (path == Common.ConfigPath)
            {
                data = Common.Text(RenderConfig(Common.Utf8.GetString(data), profile));
            }

            Write(path, data, "создан (проектный)");
        }

        foreach (var folder in KeepFolders)
        {
            var keep = $"{folder}/.gitkeep";
            if (!File.Exists(Common.FullPath(root, keep)))
            {
                Write(keep, [], "создан");
            }
        }

        foreach (var (path, data) in plan.Managed)
        {
            Write(path, data, "набор");
        }

        var existingAgents = Shared.ReadIfExists(root, "AGENTS.md");
        var agents = AgentsMd.Compose(plan.AgentsBlock, existingAgents, content);
        Write("AGENTS.md", Common.Text(agents),
            existingAgents is null ? "создан" : "блок набора добавлен, ваш текст сохранён как проектная часть");

        if (!o.DryRun)
        {
            Shared.Pin(root, Common.KitVersion);
        }

        actions.Add((Common.ToolManifestPath, $"версия {Common.KitVersion} закреплена"));

        var kitLock = new KitLock
        {
            Version = Common.KitVersion,
            Profile = profile,
            AgentsBlockSha256 = Common.Sha256(plan.AgentsBlock),
        };
        foreach (var (path, data) in plan.Managed)
        {
            kitLock.Files[path] = Common.ContentSha256(data);
        }

        Write(Common.LockPath, Common.Text(kitLock.ToJson()), "создан");

        if (solution is not null)
        {
            foreach (var path in solution.Added)
            {
                actions.Add((solution.FileName, $"Solution Items: добавлена ссылка {path}"));
            }

            foreach (var path in solution.Removed)
            {
                actions.Add((solution.FileName, $"Solution Items: удалена ссылка {path}"));
            }

            if (!o.DryRun)
            {
                solution.Apply();
            }
        }

        output.WriteLine(o.DryRun
            ? "Пробный запуск, ничего не записано:"
            : $"Набор {Common.KitVersion} установлен, профиль {profile}.");
        foreach (var (path, what) in actions)
        {
            output.WriteLine($"  {path} - {what}");
        }

        if (!o.DryRun)
        {
            output.WriteLine("Дальше: agent-kit check, затем попросите агента «Познакомься с репозиторием».");
        }

        return 0;
    }

    internal static string RenderConfig(string template, string profile) =>
        Regex.Replace(template, @"^profile:\s*\S+", $"profile: {profile}", RegexOptions.Multiline);

    /// <summary>Предупреждает о перезаписи и спрашивает подтверждение. Без диалога - отказ с подсказкой про --force.</summary>
    private static bool ConfirmOverwrite(List<string> conflicts, TextWriter output, TextReader? input)
    {
        output.WriteLine(
            "ВНИМАНИЕ: в проекте уже есть файлы, которые набор перезапишет, ваши правки в них будут потеряны:");
        conflicts.ForEach(c => output.WriteLine($"  {c}"));

        if (input is null)
        {
            output.WriteLine(
                "Диалог недоступен. Проверьте файлы и запустите с --force, чтобы перезаписать без вопроса.");
            return false;
        }

        output.Write("Перезаписать? [y/N]: ");
        var answer = input.ReadLine()?.Trim();
        if (answer is not null && (answer.Equals("y", StringComparison.OrdinalIgnoreCase) ||
                                   answer.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
                                   answer.Equals("д", StringComparison.OrdinalIgnoreCase) ||
                                   answer.Equals("да", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        output.WriteLine("Отменено, ничего не записано.");
        return false;
    }
}
