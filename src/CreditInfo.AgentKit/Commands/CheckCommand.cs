using CreditInfo.AgentKit.Configuration;
using CreditInfo.AgentKit.Rendering;

namespace CreditInfo.AgentKit.Commands;

internal enum Severity
{
    Info,
    Warning,
    Error
}

internal sealed record Finding(Severity Severity, string Message);

internal static class CheckCommand
{
    public static int Run(Options o, TextWriter output)
    {
        var findings = Evaluate(o.Path, out var enforcement);
        if (enforcement == "off")
        {
            output.WriteLine("agent-kit check отключён (enforcement.check: off).");
            return 0;
        }

        foreach (var f in findings)
        {
            var tag = f.Severity switch { Severity.Error => "ОШИБКА", Severity.Warning => "ВНИМАНИЕ", _ => "инфо" };
            output.WriteLine($"[{tag}] {f.Message}");
        }

        var errors = findings.Count(f => f.Severity == Severity.Error);
        output.WriteLine(errors == 0 ? "Проверка пройдена." : $"Проверка: ошибок {errors}.");
        return enforcement == "block" && errors > 0 ? 1 : 0;
    }

    internal static List<Finding> Evaluate(string root, out string enforcement)
    {
        var findings = new List<Finding>();
        enforcement = "warn";

        var lockText = Shared.ReadIfExists(root, Common.LockPath);
        var configText = Shared.ReadIfExists(root, Common.ConfigPath);
        if (lockText is null)
        {
            findings.Add(new(Severity.Error, "Нет .agents/kit.lock: набор не установлен (agent-kit init)."));
            return findings;
        }

        KitLock kitLock;
        try
        {
            kitLock = KitLock.Parse(lockText);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            findings.Add(new(Severity.Error, $".agents/kit.lock не читается: {e.Message}"));
            return findings;
        }

        KitConfig? config = null;
        if (configText is null)
        {
            findings.Add(new(Severity.Error, "Нет .agents/config.yaml."));
        }
        else
        {
            try
            {
                config = KitConfig.Parse(configText);
                enforcement = config.Enforcement.Check;
                if (enforcement is not ("off" or "warn" or "block"))
                {
                    findings.Add(
                        new(Severity.Error, $"enforcement.check: «{enforcement}», допустимо off, warn, block."));
                    enforcement = "warn";
                }
            }
            catch (Exception e)
            {
                findings.Add(new(Severity.Error, $".agents/config.yaml не читается: {e.Message}"));
            }
        }

        if (config is not null)
        {
            if (config.Profile != kitLock.Profile)
            {
                findings.Add(new(Severity.Warning,
                    $"Профиль в config.yaml ({config.Profile}) не совпадает с установленным ({kitLock.Profile}): выполните agent-kit update."));
            }
        }

        var pin = Shared.PinnedVersion(root);
        if (pin is null)
        {
            findings.Add(new(Severity.Error,
                $"В {Common.ToolManifestPath} нет закреплённой версии {Common.ToolPackageId}."));
        }
        else if (pin != kitLock.Version)
        {
            findings.Add(new(Severity.Error,
                $"Версия в {Common.ToolManifestPath} ({pin}) не совпадает с kit.lock ({kitLock.Version}): выполните agent-kit update."));
        }

        if (Shared.Compare(Common.KitVersion, kitLock.Version) != 0)
        {
            findings.Add(new(Severity.Warning,
                $"Запущен инструмент {Common.KitVersion}, в проекте набор {kitLock.Version}."));
        }

        foreach (var (path, sha) in kitLock.Files)
        {
            var full = Common.FullPath(root, path);
            if (!File.Exists(full))
            {
                findings.Add(new(Severity.Error, $"Нет файла набора {path}."));
            }
            else if (Common.ContentSha256(File.ReadAllBytes(full)) != sha)
            {
                findings.Add(new(Severity.Error,
                    $"Файл набора {path} изменён руками. Правки вносятся в репозиторий набора."));
            }
        }

        var agents = Shared.ReadIfExists(root, "AGENTS.md");
        if (agents is null)
        {
            findings.Add(new(Severity.Error, "Нет AGENTS.md."));
        }
        else
        {
            var block = AgentsMd.ExtractBlock(agents);
            if (block is null)
            {
                findings.Add(new(Severity.Error,
                    "В AGENTS.md нет блока набора (маркеры agent-kit:begin / agent-kit:end)."));
            }
            else
            {
                if (Common.Sha256(block) != kitLock.AgentsBlockSha256)
                {
                    findings.Add(new(Severity.Error, "Блок набора в AGENTS.md изменён руками."));
                }

                var lines = block.Count(c => c == '\n') + 1;
                if (lines > 120)
                {
                    findings.Add(new(Severity.Warning,
                        $"Блок набора в AGENTS.md занимает {lines} строк (больше 120)."));
                }
            }

            if (agents.Contains("не заполнено", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new(Severity.Info,
                    "В проектной части AGENTS.md есть незаполненные разделы (навык repo-intro)."));
            }
        }

        var local = Shared.ReadIfExists(root, Common.LocalForbiddenPath);
        if (local is not null && Plan.ReadMasks(local).Any(l => l.TrimStart().StartsWith('!')))
        {
            findings.Add(new(Severity.Error,
                "В forbidden-files.local есть маска с «!»: локальный список только добавляет запреты."));
        }

        return findings;
    }
}
