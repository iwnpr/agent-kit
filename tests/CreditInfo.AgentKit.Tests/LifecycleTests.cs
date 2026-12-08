using AwesomeAssertions;
using CreditInfo.AgentKit.Commands;
using CreditInfo.AgentKit.Configuration;

namespace CreditInfo.AgentKit.Tests;

public class LifecycleTests
{
    public static TheoryData<string> Profiles => new()
    {
        { "service" },
        { "library" },
        { "legacy" },
    };

    private static (int Code, string Output) Init(string dir, string profile) =>
        TestSupport.Run(w => InitCommand.Run(
            new Options { Path = dir, Profile = profile }, TestSupport.Content(), w));

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Init_on_empty_folder_gives_clean_check(string profile)
    {
        var dir = TestSupport.TempDir();

        Init(dir, profile).Code.Should().Be(0);

        var findings = CheckCommand.Evaluate(dir, out _);
        findings.Where(f => f.Severity == Severity.Error).Should().BeEmpty();
        File.ReadAllText(Path.Combine(dir, ".agents", "config.yaml")).Should().NotContain("tools:");

        using var lockJson =
            System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, ".agents", "kit.lock")));
        lockJson.RootElement.EnumerateObject().Select(p => p.Name).Should()
            .Equal("version", "profile", "agentsBlockSha256", "files");

        var kitLock = KitLock.Parse(File.ReadAllText(Path.Combine(dir, ".agents", "kit.lock")));
        kitLock.Files.Should().ContainKey(".agents/routing.md");
        File.ReadAllText(Path.Combine(dir, "AGENTS.md")).Should().Contain(".agents/routing.md").And.NotContain("| Когда | Файл |");
        var expectedFiles = kitLock.Files.Keys.Concat(new[]
        {
            ".agents/config.yaml",
            ".agents/forbidden-files.local",
            ".agents/kit.lock",
            ".config/dotnet-tools.json",
            ".editorconfig",
            "AGENTS.md",
            "docs/decisions/.gitkeep",
            "docs/pitfalls.md",
            "docs/progress/.gitkeep",
            "docs/reviews/.gitkeep",
            "docs/specs/.gitkeep",
        }).OrderBy(path => path, StringComparer.Ordinal);
        var actualFiles = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(dir, path).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(path => path, StringComparer.Ordinal);
        actualFiles.Should().Equal(expectedFiles);
    }

    [Fact]
    public void Init_service_profile_delivers_readme_and_passes_check()
    {
        var dir = TestSupport.TempDir();

        Init(dir, "service").Code.Should().Be(0);

        var readme = File.ReadAllText(Path.Combine(dir, ".agents", "README.md"));
        readme.ReplaceLineEndings("\n").Should().Be(TestSupport.Content().ReadText("base/.agents/README.md"));
        var (code, output) = TestSupport.Run(writer => CheckCommand.Run(new Options { Path = dir }, writer));
        code.Should().Be(0, output);
        output.Should().Contain("Проверка пройдена.");
    }

    [Fact]
    public void Init_service_profile_delivers_orchestrator_without_project_cursor()
    {
        var dir = TestSupport.TempDir();

        Init(dir, "service").Code.Should().Be(0);

        File.Exists(Path.Combine(dir, ".agents", "skills", "service-orchestrator", "SKILL.md"))
            .Should().BeTrue("профиль service должен получить навык");
        File.Exists(Path.Combine(dir, ".agents", "templates", "service-progress.md"))
            .Should().BeTrue("профиль service должен получить шаблон курсора");
        File.ReadAllText(Path.Combine(dir, ".agents", "routing.md"))
            .Should().Contain(".agents/skills/service-orchestrator/SKILL.md");
        File.Exists(Path.Combine(dir, "docs", "progress", "service.md"))
            .Should().BeFalse("проектный курсор создаёт только оркестратор, а не init");
    }

    [Theory]
    [InlineData("library")]
    [InlineData("legacy")]
    public void Init_non_service_profiles_exclude_orchestrator(string profile)
    {
        var dir = TestSupport.TempDir();

        Init(dir, profile).Code.Should().Be(0);

        File.Exists(Path.Combine(dir, ".agents", "skills", "service-orchestrator", "SKILL.md")).Should().BeFalse();
        File.Exists(Path.Combine(dir, ".agents", "templates", "service-progress.md")).Should().BeFalse();
        File.ReadAllText(Path.Combine(dir, ".agents", "routing.md"))
            .Should().NotContain(".agents/skills/service-orchestrator/SKILL.md");
        File.Exists(Path.Combine(dir, "docs", "progress", "service.md")).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Init_all_profiles_deliver_spec_orchestrator_without_state(string profile)
    {
        var dir = TestSupport.TempDir();

        Init(dir, profile).Code.Should().Be(0);
        CheckCommand.Evaluate(dir, out _).Where(finding => finding.Severity == Severity.Error).Should().BeEmpty();

        File.Exists(Path.Combine(dir, ".agents", "skills", "spec-orchestrator", "SKILL.md"))
            .Should().BeTrue("общий навык спеки должен доставляться во все профили");
        File.ReadAllText(Path.Combine(dir, ".agents", "routing.md"))
            .Should().Contain(".agents/skills/spec-orchestrator/SKILL.md");
        File.Exists(Path.Combine(dir, "docs", "progress", "service.md")).Should().BeFalse();
        File.Exists(Path.Combine(dir, "docs", "progress", "DEV-1234.md")).Should().BeFalse();
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(Path.GetFileName)
            .Should().NotContain("spec-progress.md").And.NotContain("orchestrator-memory.md");

        var serviceSkillExists = File.Exists(Path.Combine(dir, ".agents", "skills", "service-orchestrator", "SKILL.md"));
        serviceSkillExists.Should().Be(profile == "service", "прежние исключения нового сервиса должны сохраняться");
    }

    [Fact]
    public void Update_service_cursor_preserves_project_file_and_is_idempotent()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service").Code.Should().Be(0);
        var cursor = Path.Combine(dir, "docs", "progress", "service.md");
        const string cursorText = "---\ntask: DEV-1234\nphase: specs\ncurrent: none\nstatus: В работе\n" +
                                  "integration_branch: feature/DEV-1234-orders\nbase_commit: 0123456789abcdef\n" +
                                  "next_action: select-spec\nupdated: 2026-11-26\n---\n\n" +
                                  "# DEV-1234: состояние сервиса\n";
        File.WriteAllText(cursor, cursorText);
        var specProgress = Path.Combine(dir, "docs", "progress", "DEV-1234.md");
        const string specProgressText = "---\ntask: DEV-1234\nstatus: В работе\nstep: 9\n---\n\n# DEV-1234: состояние\n";
        File.WriteAllText(specProgress, specProgressText);

        var (firstCode, _) =
            TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir }, TestSupport.Content(), w));
        firstCode.Should().Be(0);
        File.ReadAllText(cursor).Should().Be(cursorText);
        File.ReadAllText(specProgress).Should().Be(specProgressText);
        var afterFirstUpdate = SnapshotFiles(dir);

        var (secondCode, secondOutput) =
            TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir }, TestSupport.Content(), w));

        secondCode.Should().Be(0);
        secondOutput.Should().Contain("изменений нет");
        File.ReadAllText(cursor).Should().Be(cursorText);
        File.ReadAllText(specProgress).Should().Be(specProgressText);
        var afterSecondUpdate = SnapshotFiles(dir);
        afterSecondUpdate.Keys.Order().Should().Equal(afterFirstUpdate.Keys.Order());
        foreach (var path in afterFirstUpdate.Keys)
        {
            afterSecondUpdate[path].Should().Equal(afterFirstUpdate[path], path);
        }
    }

    private static Dictionary<string, byte[]> SnapshotFiles(string dir) =>
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories).ToDictionary(
            path => Path.GetRelativePath(dir, path).Replace(Path.DirectorySeparatorChar, '/'),
            File.ReadAllBytes,
            StringComparer.Ordinal);

    private static (int Code, string Output) InitWithAnswer(string dir, string? answer) =>
        TestSupport.Run(w => InitCommand.Run(
            new Options { Path = dir, Profile = "service" }, TestSupport.Content(), w,
            answer is null ? null : new StringReader(answer + "\n")));

    private static string CreateConflictingFile(string dir)
    {
        var path = Path.Combine(dir, ".agents", "rules", "git.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "мои правки");
        return path;
    }

    [Fact]
    public void Init_with_conflict_and_no_dialog_warns_and_refuses()
    {
        var dir = TestSupport.TempDir();
        var path = CreateConflictingFile(dir);

        var (code, output) = InitWithAnswer(dir, null);

        code.Should().Be(1);
        output.Should().Contain("перезапишет").And.Contain("--force");
        File.ReadAllText(path).Should().Be("мои правки");
    }

    [Fact]
    public void Init_with_conflict_and_declined_confirmation_writes_nothing()
    {
        var dir = TestSupport.TempDir();
        var path = CreateConflictingFile(dir);

        var (code, _) = InitWithAnswer(dir, "n");

        code.Should().Be(1);
        File.ReadAllText(path).Should().Be("мои правки");
        File.Exists(Path.Combine(dir, ".agents", "kit.lock")).Should().BeFalse();
    }

    [Fact]
    public void Init_with_conflict_and_confirmation_overwrites_file()
    {
        var dir = TestSupport.TempDir();
        var path = CreateConflictingFile(dir);

        var (code, _) = InitWithAnswer(dir, "y");

        code.Should().Be(0);
        File.ReadAllText(path).Should().NotBe("мои правки");
        File.Exists(Path.Combine(dir, ".agents", "kit.lock")).Should().BeTrue();
    }

    [Fact]
    public void Init_twice_is_refused()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");

        Init(dir, "service").Code.Should().Be(1);
    }

    [Fact]
    public void Init_keeps_existing_agents_md_as_project_part()
    {
        var dir = TestSupport.TempDir();
        File.WriteAllText(Path.Combine(dir, "AGENTS.md"), "# Мой сервис\n\nСвои правила.\n");

        Init(dir, "service").Code.Should().Be(0);

        var text = File.ReadAllText(Path.Combine(dir, "AGENTS.md"));
        text.Should().StartWith("<!-- agent-kit:begin");
        text.Should().Contain("# Мой сервис").And.Contain("Свои правила.");
    }

    [Fact]
    public void Check_detects_hand_edit_of_managed_file_and_update_refuses_without_force()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var rule = Path.Combine(dir, ".agents", "rules", "git.md");
        File.AppendAllText(rule, "\nправка руками\n");

        CheckCommand.Evaluate(dir, out _).Should()
            .Contain(f => f.Severity == Severity.Error && f.Message.Contains("git.md"));

        var (code, _) = TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir }, TestSupport.Content(), w));
        code.Should().Be(1);

        var (forced, _) = TestSupport.Run(w =>
            UpdateCommand.Run(new Options { Path = dir, Force = true }, TestSupport.Content(), w));
        forced.Should().Be(0);
        CheckCommand.Evaluate(dir, out _).Where(f => f.Severity == Severity.Error).Should().BeEmpty();
    }

    private static void ConvertToCrlf(string path)
    {
        var text = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\n", "\r\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Update_treats_crlf_only_difference_as_unchanged()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var rule = Path.Combine(dir, ".agents", "rules", "git.md");
        var skill = Directory.GetFiles(Path.Combine(dir, ".agents", "skills"), "SKILL.md", SearchOption.AllDirectories)
            .First();
        ConvertToCrlf(rule);
        ConvertToCrlf(skill);
        var ruleBytes = File.ReadAllBytes(rule);
        var skillBytes = File.ReadAllBytes(skill);

        CheckCommand.Evaluate(dir, out _).Where(f => f.Severity == Severity.Error).Should().BeEmpty();
        var (code, output) =
            TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir }, TestSupport.Content(), w));

        code.Should().Be(0);
        output.Should().Contain("изменений нет");
        File.ReadAllBytes(rule).Should().Equal(ruleBytes);
        File.ReadAllBytes(skill).Should().Equal(skillBytes);
    }

    [Fact]
    public void Check_passes_when_all_managed_files_have_crlf()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var lockFile = KitLock.Parse(File.ReadAllText(Path.Combine(dir, ".agents", "kit.lock")));
        foreach (var path in lockFile.Files.Keys)
        {
            ConvertToCrlf(Common.FullPath(dir, path));
        }

        CheckCommand.Evaluate(dir, out _).Where(f => f.Severity == Severity.Error).Should().BeEmpty();
    }

    [Fact]
    public void Real_edit_in_crlf_file_is_still_detected()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var rule = Path.Combine(dir, ".agents", "rules", "git.md");
        ConvertToCrlf(rule);
        File.AppendAllText(rule, "правка руками\r\n");

        CheckCommand.Evaluate(dir, out _).Should()
            .Contain(f => f.Severity == Severity.Error && f.Message.Contains("git.md"));
        TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir }, TestSupport.Content(), w)).Code.Should()
            .Be(1);
    }

    [Fact]
    public void Update_is_idempotent_and_does_not_touch_project_files()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var pitfalls = Path.Combine(dir, "docs", "pitfalls.md");
        File.AppendAllText(pitfalls, "\nмоя заметка\n");
        var agentsBefore = File.ReadAllText(Path.Combine(dir, "AGENTS.md"));

        var (code, output) =
            TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir }, TestSupport.Content(), w));

        code.Should().Be(0);
        output.Should().Contain("изменений нет");
        File.ReadAllText(pitfalls).Should().Contain("моя заметка");
        File.ReadAllText(Path.Combine(dir, "AGENTS.md")).Should().Be(agentsBefore);
    }

    [Fact]
    public void Check_detects_hand_edit_of_agents_block()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var path = Path.Combine(dir, "AGENTS.md");
        File.WriteAllText(path,
            File.ReadAllText(path).Replace("Блок управляется", "Блок правят руками", StringComparison.Ordinal));

        CheckCommand.Evaluate(dir, out _).Should()
            .Contain(f => f.Severity == Severity.Error && f.Message.Contains("AGENTS.md"));
    }

    [Fact]
    public void Library_profile_excludes_design_skills()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "library");

        Directory.Exists(Path.Combine(dir, ".agents", "skills", "design-dr")).Should().BeFalse();
        Directory.Exists(Path.Combine(dir, ".agents", "skills", "write-spec")).Should().BeTrue();
        File.ReadAllText(Path.Combine(dir, ".agents", "routing.md")).Should().NotContain(".agents/skills/design-dr/SKILL.md");
    }

    [Fact]
    public void Block_in_enforcement_block_mode_returns_nonzero_on_errors()
    {
        var dir = TestSupport.TempDir();
        Init(dir, "service");
        var config = Path.Combine(dir, ".agents", "config.yaml");
        File.WriteAllText(config,
            File.ReadAllText(config).Replace("check: warn", "check: block", StringComparison.Ordinal));
        File.AppendAllText(Path.Combine(dir, ".agents", "rules", "git.md"), "x");

        TestSupport.Run(w => CheckCommand.Run(new Options { Path = dir }, w)).Code.Should().Be(1);
    }

    [Fact]
    public void Removed_tools_option_is_rejected_as_unknown()
    {
        var act = () => Options.Parse(["--tools"]);

        act.Should().Throw<ArgumentException>().WithMessage("Неизвестный параметр: --tools");
    }
}
