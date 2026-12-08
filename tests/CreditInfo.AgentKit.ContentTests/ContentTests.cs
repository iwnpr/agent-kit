using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using CreditInfo.AgentKit.Content;

namespace CreditInfo.AgentKit.ContentTests;

public class ContentTests
{
    private const string RunScenarioPath = "docs/run-scenario.md";
    private const string SessionRequirement = @"нов\w+(?:\s+управляющ\w+)?\s+сесси\w+";
    private const string FileStateRequirement =
        @"\bвосстанов\w*[^.!?\n]*\bпо\s+(?:спек\w+\s*,\s*)?(?:`?(?:docs/progress/)?service\.md\b|файл\w*\s+состояни\w+)";
    private const string SelectedEnvironment = @"(?:выбранн|согласованн)\w+\s+(?:агентн\w+\s+)?сред\w*";
    private const string StopRequirement =
        @"(?m)^(?=[^\n]*(?:противореч|несовпаден|расхожд))(?=[^\n]*останов)[^\n]+";
    private const string OpenRepository = @"\bкор(?:ень|н\w+|нев\w+)\b";
    private const string ReadSkill =
        @"(?:чита|прочит|прочт|откро|откры)\w*\s+(?:нужн\w+\s+|соответствующ\w+\s+)?(?:файл\s+)?\x60?[^\s\x60]*SKILL\.md";
    private const string NoGlobalRegistration =
        @"(?:без\s+глобальн\w+\s+регистрац|глобальн\w+\s+регистрац\w+(?:\s+навык\w+)?\s+не|не\s+требу\w+[^\n]*глобальн\w+\s+регистрац)";
    private const RegexOptions DocumentationOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly string Root = FindRoot();
    private static readonly KitContent Content = KitContent.FromDirectory(Path.Combine(Root, "content"));

    private static IEnumerable<string> Base(string prefix) => Content.Paths("base/").Where(p => p.StartsWith(prefix, StringComparison.Ordinal));

    [Fact]
    public void Skills_have_name_description_when_and_name_matches_folder()
    {
        foreach (var path in Base(".agents/skills/").Where(p => p.EndsWith("/SKILL.md", StringComparison.Ordinal)))
        {
            var h = Common.ReadHeader(Content.ReadText($"base/{path}"));
            var folder = path.Split('/')[2];
            h.Should().ContainKey("name", path);
            h["name"].Should().Be(folder, path);
            h.GetValueOrDefault("description").Should().NotBeNullOrWhiteSpace(path);
            h.GetValueOrDefault("when").Should().NotBeNullOrWhiteSpace(path);
        }
    }

    [Fact]
    public void Rules_and_articles_have_when()
    {
        var files = Base(".agents/rules/").Concat(Base(".agents/articles/")).Where(p => p.EndsWith(".md", StringComparison.Ordinal));
        foreach (var path in files)
        {
            Common.ReadHeader(Content.ReadText($"base/{path}")).GetValueOrDefault("when")
                .Should().NotBeNullOrWhiteSpace(path);
        }
    }

    [Fact]
    public void Articles_match_lock()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "articles.lock.json")));
        var locked = doc.RootElement.GetProperty("files").EnumerateArray()
            .ToDictionary(f => f.GetProperty("path").GetString()!, f => f.GetProperty("sha256").GetString()!);

        var actual = Content.Paths("").Where(p => p.StartsWith("base/.agents/articles/", StringComparison.Ordinal))
            .ToDictionary(p => "content/" + p, p => Common.Sha256(Content.Read(p)));

        actual.Keys.Order().Should().Equal(locked.Keys.Order());
        foreach (var (path, sha) in actual)
        {
            locked[path].Should().Be(sha, path);
        }
    }

    [Fact]
    public void Template_references_in_skills_exist()
    {
        var rx = new Regex(@"\.agents/templates/[\w\-.]+\.md");
        foreach (var path in Base(".agents/skills/").Concat(Base(".agents/rules/")))
        {
            foreach (Match m in rx.Matches(Content.ReadText($"base/{path}")))
            {
                Content.Exists("base/" + m.Value).Should().BeTrue($"{path} ссылается на {m.Value}");
            }
        }
    }

    [Fact]
    public void Referenced_files_in_managed_md_exist()
    {
        var rx = new Regex(@"`(\.agents/[\w\-./]+\.md)`");
        foreach (var profile in Plan.Profiles(Content))
        {
            var plan = Plan.Build(Content, profile, Common.KitVersion);
            foreach (Match match in rx.Matches(plan.AgentsBlock))
            {
                plan.Managed.Should().ContainKey(match.Groups[1].Value, profile);
            }
        }
    }

    [Fact]
    public void Profiles_are_valid_and_exclusions_match_files()
    {
        foreach (var name in new[] { "service", "library", "legacy" })
        {
            var profile = Configuration.ProfileDefinition.Parse(Content.ReadText($"profiles/{name}/profile.yaml"));
            profile.Description.Should().NotBeNullOrWhiteSpace(name);
            foreach (var pattern in profile.Exclude)
            {
                Base("").Any(p => Common.GlobMatch(pattern, p)).Should().BeTrue($"{name}: маска {pattern} ничего не исключает");
            }
        }
    }

    [Fact]
    public void Forbidden_files_negations_are_bare_names_and_follow_a_mask()
    {
        foreach (var path in new[] { "base/.agents/forbidden-files", "profiles/legacy/.agents/forbidden-files" })
        {
            var hasPreviousMask = false;
            foreach (var raw in Content.ReadText(path).Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                if (line.StartsWith('!'))
                {
                    line.Contains('/', StringComparison.Ordinal).Should().BeFalse($"{path}: исключение должно быть голым именем файла");
                    hasPreviousMask.Should().BeTrue($"{path}: перед {line} должна быть маска");
                }
                else
                {
                    hasPreviousMask = true;
                }
            }
        }
    }

    [Fact]
    public void Legacy_forbidden_files_common_part_matches_base()
    {
        static string WithoutHeader(string text) =>
            Common.NormalizeNewlines(text)[(Common.NormalizeNewlines(text).IndexOf("\n\n", StringComparison.Ordinal) + 2)..];

        var baseCommon = WithoutHeader(Content.ReadText("base/.agents/forbidden-files")).TrimEnd();
        var legacyCommon = WithoutHeader(Content.ReadText("profiles/legacy/.agents/forbidden-files"));
        legacyCommon = legacyCommon[..legacyCommon.IndexOf("# --- Только для legacy ---", StringComparison.Ordinal)].TrimEnd();

        legacyCommon.Should().Be(baseCommon);
    }

    [Fact]
    public void Forbidden_files_local_has_no_negation_and_is_in_scaffold()
    {
        Content.ReadText("scaffold/.agents/forbidden-files.local").Split('\n')
            .Where(l => l.TrimStart().StartsWith('!')).Should().BeEmpty();
    }

    [Fact]
    public void Spec_and_progress_template_statuses_exist_in_process()
    {
        var process = Content.ReadText("base/.agents/rules/process.md");
        var rx = new Regex(@"^status:.*?#\s*(.+)$", RegexOptions.Multiline);
        foreach (var template in new[] { "spec.md", "progress.md" })
        {
            var text = Content.ReadText($"base/.agents/templates/{template}");
            foreach (Match m in rx.Matches(text))
            {
                foreach (var status in m.Groups[1].Value.Split('|', StringSplitOptions.TrimEntries))
                {
                    process.Should().Contain(status, $"{template}: статус «{status}» не описан в process.md");
                }
            }
        }
    }

    [Fact]
    public void Spec_and_adr_paths_include_document_type()
    {
        var expected = new[]
        {
            (Path: "base/.agents/rules/process.md", Value: "docs/specs/spec-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/rules/process.md", Value: "docs/decisions/adr-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/rules/git.md", Value: "docs/specs/spec-DEV-1234-credit-report-cache.md"),
            (Path: "base/.agents/skills/write-spec/SKILL.md", Value: "docs/specs/spec-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/skills/write-spec/SKILL.md", Value: "docs/specs/spec-DEV-XXXX-NN-<описание>.md"),
            (Path: "base/.agents/skills/write-adr/SKILL.md", Value: "docs/decisions/adr-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/templates/spec.md", Value: "docs/specs/spec-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/templates/decision.md", Value: "docs/decisions/adr-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/templates/progress.md", Value: "docs/specs/spec-DEV-XXXX-<описание>.md"),
            (Path: "base/.agents/templates/report.md", Value: "docs/specs/spec-DEV-XXXX-<описание>.md"),
            (Path: "base/.gitlab/merge_request_templates/Default.md", Value: "docs/specs/spec-DEV-XXXX-<описание>.md")
        };

        foreach (var (path, value) in expected)
        {
            Content.ReadText(path).Should().Contain(value, path);
        }
    }

    [Fact]
    public void Context_recovery_uses_only_prefixed_spec_names()
    {
        Content.ReadText("base/.agents/rules/process.md")
            .Should().Contain("найди спеку по маске `docs/specs/spec-DEV-XXXX-*.md`");
    }

    [Fact]
    public void Adr_examples_do_not_include_spec_number()
    {
        foreach (var path in new[]
                 {
                     "base/.agents/rules/process.md",
                     "base/.agents/skills/write-adr/SKILL.md",
                     "base/.agents/templates/decision.md"
                 })
        {
            Content.ReadText(path).Should().NotContain("docs/decisions/adr-DEV-XXXX-NN", path);
        }
    }

    [Fact]
    public void Own_managed_content_has_no_document_paths_without_type_prefix()
    {
        var files = Base(".agents/rules/")
            .Concat(Base(".agents/skills/"))
            .Concat(Base(".agents/templates/"))
            .Concat(Base(".gitlab/merge_request_templates/"));

        foreach (var path in files)
        {
            var text = Content.ReadText($"base/{path}");
            text.Should().NotContain("docs/specs/DEV-", path);
            text.Should().NotContain("docs/decisions/DEV-", path);
        }
    }

    [Fact]
    public void Service_orchestrator_skill_has_expected_header_and_sections()
    {
        const string path = "base/.agents/skills/service-orchestrator/SKILL.md";
        Content.Exists(path).Should().BeTrue("навык service-orchestrator должен входить в базовое содержимое");

        var text = Content.ReadText(path);
        var header = Common.ReadHeader(text);
        header["name"].Should().Be("service-orchestrator");
        header["description"].Should().Be(
            "Восстанавливает состояние нового сервиса и направляет к следующему навыку проектирования или спеки");
        header["when"].Should().Be(
            "человек начинает или продолжает новый сервис, спрашивает следующий шаг или следующую спеку по docs/progress/service.md");

        foreach (var section in new[] { "Роль", "Вход", "Шаги", "Стоп-условия", "Выход", "Передача" })
        {
            text.Should().Contain($"## {section}", $"{path}: отсутствует раздел «{section}»");
        }
    }

    [Fact]
    public void Service_orchestrator_skill_recovers_state_and_enforces_stops()
    {
        const string path = "base/.agents/skills/service-orchestrator/SKILL.md";
        Content.Exists(path).Should().BeTrue(path);
        var text = Content.ReadText(path);

        var expected = new[]
        {
            "Начинаем новый сервис",
            "DEV-XXXX: продолжаем сервис по docs/progress/service.md",
            "DEV-XXXX: что дальше по сервису?",
            "DEV-XXXX: какая спека следующая?",
            "design", "specs", "done", "current", "next_action",
            "select-spec", "wait-for-integration", "open-final-mr",
            "docs/progress/design.md", "docs/progress/DEV-XXXX-NN.md", "docs/roadmap.md",
            "base_commit", "integration_branch", "Jira", "DR", "ADR", "чат", "подагент"
        };
        foreach (var value in expected)
        {
            text.Should().Contain(value, $"{path}: не описано «{value}»");
        }
    }

    [Fact]
    public void Service_progress_template_has_canonical_cursor_contract()
    {
        const string path = "base/.agents/templates/service-progress.md";
        Content.Exists(path).Should().BeTrue("шаблон курсора сервиса должен входить в базовое содержимое");
        var text = Content.ReadText(path);

        var expected = new[]
        {
            "task: DEV-XXXX", "phase: design", "current: design", "status: В работе",
            "integration_branch: feature/DEV-XXXX-<описание-сервиса>", "base_commit: <hash>",
            "next_action: new-service-start", "updated: <ГГГГ-ММ-ДД>",
            "specs", "done", "DEV-XXXX-NN", "none", "Ожидает человека", "Закрыта",
            "select-spec", "wait-for-integration", "open-final-mr",
            "# DEV-XXXX: состояние сервиса", "## Следующее действие", "## Ожидает человека",
            "## Проверить перед продолжением", "docs/progress/service.md", "base_commit"
        };
        foreach (var value in expected)
        {
            text.Should().Contain(value, $"{path}: отсутствует «{value}»");
        }

        var withoutComments = Regex.Replace(text, "<!--.*?-->", "", RegexOptions.Singleline);
        withoutComments.Split('\n').Length.Should().BeLessThanOrEqualTo(30, "курсор не должен превращаться в журнал");

        var process = Content.ReadText("base/.agents/rules/process.md");
        foreach (var status in new[] { "В работе", "Ожидает человека", "Закрыта" })
        {
            process.Should().Contain(status, $"process.md: не описан статус «{status}»");
        }
    }

    [Fact]
    public void Service_orchestrator_integration_references_are_consistent()
    {
        var expectations = new Dictionary<string, string[]>
        {
            ["base/.agents/rules/process.md"] =
                [".agents/skills/service-orchestrator/SKILL.md", "docs/progress/service.md", "base_commit", "интеграционн"],
            ["base/.agents/rules/git.md"] =
                ["feature/DEV-XXXX-<описание-сервиса>", "chore/DEV-XXXX-design", "feature/DEV-XXXX-NN-<описание>",
                    "docs/progress/service.md", "base_commit", "интеграционн"],
            ["base/.agents/skills/new-service-start/SKILL.md"] =
                [".agents/templates/service-progress.md", "docs/progress/service.md", "интеграционн"],
            ["base/.agents/skills/design-roadmap/SKILL.md"] =
                ["docs/progress/service.md", "phase: specs", "service-orchestrator"],
            ["base/.agents/skills/write-spec/SKILL.md"] =
                ["docs/progress/service.md", "current", "base_commit", "интеграционн"],
            ["base/.agents/skills/close-task/SKILL.md"] =
                ["docs/progress/service.md", "service-orchestrator", "интеграционн"],
            ["agents-md/managed.md"] = ["SKILL.md", "не регистрирует"],
            ["base/.agents/README.md"] =
                ["service-orchestrator", "DEV-XXXX: продолжаем сервис по docs/progress/service.md"]
        };

        foreach (var (path, values) in expectations)
        {
            var text = Content.ReadText(path);
            foreach (var value in values)
            {
                text.Should().Contain(value, $"{path}: отсутствует согласованная ссылка «{value}»");
            }
        }

        const string readmePath = "base/.agents/README.md";
        AssertDirectSkillLaunch(Content.ReadText(readmePath), readmePath);
    }

    [Fact]
    public void Service_orchestrator_has_no_memory_file_or_instruction()
    {
        var markdownFiles = Content.Paths("").Where(path => path.EndsWith(".md", StringComparison.Ordinal));
        foreach (var path in markdownFiles)
        {
            path.Should().NotEndWith("orchestrator-memory.md");
            Content.ReadText(path).Should().NotContain("orchestrator-memory.md", path);
        }
    }

    [Fact]
    public void Service_orchestrator_documentation_covers_work_and_design_boundaries()
    {
        using var scope = new AssertionScope();
        const string designPath = "docs/design/12-service-orchestrator.md";
        File.Exists(Path.Combine(Root, designPath)).Should().BeTrue("документ должен фиксировать актуальные решения");
        var design = File.ReadAllText(Path.Combine(Root, designPath));
        foreach (var value in new[]
                 {
                     "design", "specs", "done", "integration_branch", "base_commit",
                     "docs/progress/service.md", "DR", "ADR"
                 })
        {
            design.Should().Contain(value, $"{designPath}: не описано «{value}»");
        }

        AssertDocumentationMatches(design, SelectedEnvironment, designPath, "провести ручную приёмку в выбранной агентной среде");

        const string guidePath = "docs/developer-guide.md";
        var guide = File.ReadAllText(Path.Combine(Root, guidePath));
        foreach (var value in new[]
                 {
                     "service-orchestrator", "docs/progress/service.md", "интеграционн",
                     "DR - целостное", "ADR - одно решение", "service.md` - текущая точка работы"
                 })
        {
            guide.Should().Contain(value, $"{guidePath}: не описано «{value}»");
        }

        AssertDirectSkillLaunch(guide, guidePath);

        var scenario = File.ReadAllText(Path.Combine(Root, RunScenarioPath));
        scenario.Should().Contain("docs/progress/service.md").And.Contain("base_commit");

        var readme = File.ReadAllText(Path.Combine(Root, "README.md"));
        readme.Should().Contain("service-orchestrator").And.Contain("docs/design/12-service-orchestrator.md");
    }

    [Theory]
    [InlineData("6.3", "service-orchestrator")]
    [InlineData("7.4", "spec-orchestrator")]
    public void Manual_acceptance_scenario_documents_recovery_stop_and_recording(string section, string skill)
    {
        var source = $"{RunScenarioPath} § {section}";
        var scenario = ReadDocumentationSection(RunScenarioPath, section);
        using var scope = new AssertionScope();

        scenario.Should().Contain(skill, $"{source}: сценарий должен запускать нужный оркестратор");
        AssertDocumentationMatches(scenario, SessionRequirement, source, "восстановить состояние в новой сессии");
        AssertDocumentationMatches(scenario, @"без[^\n]*(?:чат|истори\w+\s+переписк)", source, "начать без предыдущего чата");
        AssertDocumentationMatches(scenario, FileStateRequirement, source, "использовать файловое состояние");
        AssertDocumentationMatches(scenario, @"\b(?:git|ветк\w+|коммит\w+)\b", source, "проверить состояние Git");
        AssertDocumentationMatches(scenario, @"\bшаг\w*\b", source, "сверить восстановленный шаг");
        AssertDocumentationMatches(scenario, @"\bрол\w*\b", source, "сверить восстановленную роль");
        AssertDocumentationMatches(scenario, StopRequirement, source, "остановиться при противоречии");
        AssertDocumentationMatches(scenario, @"(?:без\s+[^\n]*исправлен|не\s+исправля)", source, "оставить состояние без исправлений");
        AssertDocumentationMatches(scenario, SelectedEnvironment, source, "использовать согласованную агентную среду");
        foreach (var value in new[] { "сред", "дат", "режим", "результат" })
        {
            AssertDocumentationMatches(scenario, $@"(?:зафиксиру|запиш|укаж|отмет)[^\n]*\b{value}\w*",
                source, $"зафиксировать итог прогона и указать «{value}»");
        }

        if (skill == "service-orchestrator")
        {
            AssertDocumentationMatches(scenario, @"од(?:ин|ного)\s+кандидат\w*", source, "предложить одного кандидата");
            AssertDocumentationMatches(scenario, @"(?:жд|дожд|ожида)[^\n]*подтвержден", source, "дождаться подтверждения");
        }
    }

    [Theory]
    [InlineData("docs/specs/spec-DEV-568-14-service-orchestrator.md", "6.4")]
    [InlineData("docs/specs/spec-DEV-568-15-spec-orchestrator.md", "6.5")]
    public void Original_orchestrator_specs_describe_manual_acceptance_in_selected_environment(string path, string section)
    {
        var scenario = ReadDocumentationSection(path, section);

        AssertDocumentationMatches(scenario, $@"{SelectedEnvironment}|adr-DEV-568-agent-environment-acceptance\.md",
            path, "провести ручную приёмку в выбранной агентной среде или сослаться на ADR о приёмке");
    }

    [Theory]
    [InlineData("Среда А")]
    [InlineData("Среда Б")]
    public void Manual_acceptance_checks_depend_on_requirements_and_allow_environment_examples(string environment)
    {
        var instructions = new Dictionary<string, string>
        {
            [SessionRequirement] = "Продолжите в новой сессии без предыдущего чата.",
            [FileStateRequirement] = "Восстановите шаг и роль по файлу состояния и Git.",
            [StopRequirement] = "Смоделируйте противоречие и проверьте остановку без исправлений."
        };
        var scenario = $"""
            Пример агентной среды — {environment}.
            Скажите «DEV-1234: продолжаем сервис по docs/progress/service.md». Сверьте восстановленные шаг и роль по текущей ветке и истории Git.
            {string.Join('\n', instructions.Values)}
            """;

        foreach (var (pattern, instruction) in instructions)
        {
            Regex.IsMatch(scenario, pattern, DocumentationOptions).Should().BeTrue(instruction);
            var scenarioWithoutInstruction = scenario.Replace(instruction, "", StringComparison.Ordinal);
            Regex.IsMatch(scenarioWithoutInstruction, pattern, DocumentationOptions).Should().BeFalse(instruction);
        }
    }

    [Fact]
    public void Spec_orchestrator_skill_has_expected_header_sections_and_mode_question()
    {
        const string path = "base/.agents/skills/spec-orchestrator/SKILL.md";
        Content.Exists(path).Should().BeTrue("навык spec-orchestrator должен входить в базовое содержимое");

        var text = Content.ReadText(path);
        var header = Common.ReadHeader(text);
        header["name"].Should().Be("spec-orchestrator");
        header["description"].Should().Be(
            "Восстанавливает состояние спеки и ведёт её в ручном режиме или через последовательных субагентов в автономном");
        header["when"].Should().Be(
            "человек начинает, продолжает или спрашивает следующий шаг задачи по спеке; service-orchestrator передал активную спеку DEV-XXXX-NN");

        foreach (var section in new[] { "Роль", "Вход", "Шаги", "Стоп-условия", "Выход", "Передача" })
        {
            text.Should().Contain($"## {section}", $"{path}: отсутствует раздел «{section}»");
        }

        foreach (var value in new[]
                 {
                     "Выберите режим выполнения спеки:",
                     "1. Ручной - агент выполняет один шаг, смена роли происходит в новой сессии.",
                     "2. Автономный - управляющий агент последовательно запускает субагентов и останавливается на человеческих гейтах.",
                     "DEV-XXXX: продолжаем спеку",
                     "DEV-XXXX: продолжаем по docs/progress/DEV-XXXX.md",
                     "DEV-XXXX: что дальше по спеке?"
                 })
        {
            text.Should().Contain(value, $"{path}: отсутствует «{value}»");
        }
    }

    [Fact]
    public void Spec_orchestrator_mode_is_session_scoped()
    {
        var text = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        foreach (var value in new[]
                 {
                     "новой управляющей сессии", "не повторя", "Режим не сохраняется",
                     ".agents/rules/process.md", "Прямой вызов", "Выбранный режим"
                 })
        {
            text.Should().Contain(value);
        }

        text.Should().NotContain("mode:");
        text.Should().NotContain("режим:");
        text.Should().NotContain("| Признак состояния |");
    }

    [Fact]
    public void Spec_orchestrator_manual_mode_uses_one_skill_and_new_role_sessions()
    {
        var text = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        foreach (var value in new[]
                 {
                     "Ручной режим", "один навык", "новой сессии", "Субагенты не используются",
                     "Автоматический повторный вход", "существующий progress-файл"
                 })
        {
            text.Should().Contain(value);
        }
    }

    [Fact]
    public void Spec_orchestrator_autonomous_mode_delegates_one_role_with_clean_context()
    {
        var text = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        foreach (var value in new[]
                 {
                     "Автономный режим", "координатор", "не выполняет продуктовую роль",
                     "чистый контекст", "одного субагента", "одну роль", "последовательно",
                     "Чат предыдущих ролей не передаётся"
                 })
        {
            text.Should().Contain(value);
        }
    }

    [Fact]
    public void Spec_orchestrator_autonomous_mode_rechecks_result_before_transition()
    {
        var text = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        foreach (var value in new[]
                 {
                     "заново читает спеку", "progress-файл и git", "нового субагента",
                     "проверяет выход по гейту", "не работают параллельно", "не исправляет"
                 })
        {
            text.Should().Contain(value);
        }
    }

    [Fact]
    public void Spec_orchestrator_preserves_human_gates()
    {
        var text = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        foreach (var value in new[]
                 {
                     "утверждении спеки", "одобрении плана", "tester: нет", "замечаниям",
                     "чек-листа валидации", "Git, MR и Jira", "стоп-условии"
                 })
        {
            text.Should().Contain(value);
        }
    }

    [Fact]
    public void Spec_orchestrator_without_subagents_offers_manual_mode()
    {
        var text = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");
        text.Should().Contain("субагенты недоступны или запрещены");
        text.Should().Contain("предложи ручной режим");
        text.Should().Contain("не имитируй автономное выполнение");
    }

    [Fact]
    public void Process_recovery_priorities_and_contradictions_are_normative()
    {
        var process = Content.ReadText("base/.agents/rules/process.md");
        foreach (var value in new[]
                 {
                     "Человек явно просит создать спеку", "Спека `Черновик`, независимо от progress-файла",
                     "Спека `Утверждена`, progress нет, тестировщик включён", "`tester: нет`",
                     "Progress `Тесты пишутся`", "Progress `Тесты готовы`", "Progress `В работе`",
                     "Progress `Ожидает ревью`", "Progress `Ревью готово`, `step` не равен 11",
                     "Progress содержит `step: 11`", "Progress `Закрыта`, есть незавершённый перенос",
                     "Спека `Готово` или progress `Закрыта`, переноса нет",
                     "Противоречие или отсутствие обязательного входа"
                 })
        {
            process.Should().Contain(value);
        }

        process.IndexOf("Спека `Черновик`", StringComparison.Ordinal).Should().BeLessThan(
            process.IndexOf("Progress `Тесты пишутся`", StringComparison.Ordinal));
        process.IndexOf("Progress содержит `step: 11`", StringComparison.Ordinal).Should().BeLessThan(
            process.IndexOf("Progress `Закрыта`, есть незавершённый перенос", StringComparison.Ordinal));
        process.Should().Contain("Остановиться без исправлений");
    }

    [Fact]
    public void Process_allowed_transitions_preserve_gates_and_role_handoff()
    {
        var process = Content.ReadText("base/.agents/rules/process.md");
        foreach (var value in new[]
                 {
                     "| 8 | 8т |", "| 8 | 9 |", "| 8т | 9 |", "| 8т | 8 |",
                     "| 9 | 10а |", "| 10а | 10б |", "| 10б | 10а |", "| 10б | 11 |", "| 11 | Закрыта |",
                     "Человек утвердил спеку", "Тесты готовы и закоммичены", "Файл ревью записан",
                     "человек закрыл чек-лист", "новой сессии", "новым субагентом"
                 })
        {
            process.Should().Contain(value);
        }
    }

    [Fact]
    public void Service_orchestrator_delegates_active_spec_to_spec_orchestrator()
    {
        var text = Content.ReadText("base/.agents/skills/service-orchestrator/SKILL.md");
        text.Should().Contain("next_action: spec-orchestrator");
        text.Should().NotContain("next_action: write-spec");
        text.Should().Contain("wait-for-integration").And.Contain("base_commit");

        var transfer = text[text.IndexOf("## Передача", StringComparison.Ordinal)..];
        transfer.Should().Contain("`spec-orchestrator`");
        foreach (var skill in new[] { "write-spec", "acceptance-tests", "implement-spec", "review-task", "address-review", "close-task" })
        {
            transfer.Should().NotContain($"`{skill}`");
        }
    }

    [Fact]
    public void Write_spec_supports_two_checked_selection_entries()
    {
        var text = Content.ReadText("base/.agents/skills/write-spec/SKILL.md");
        foreach (var value in new[]
                 {
                     "current: none", "service-orchestrator", "явный полный идентификатор",
                     "roadmap", "зависимост", "base_commit", "без повторного подтверждения",
                     "next_action: spec-orchestrator", "отдельным коммитом", "конфликтующем `current`",
                     "повреждённом курсоре", "координатору"
                 })
        {
            text.Should().Contain(value);
        }
    }

    [Fact]
    public void Spec_cycle_supports_continuation_and_tester_less_initialization()
    {
        var acceptance = Content.ReadText("base/.agents/skills/acceptance-tests/SKILL.md");
        acceptance.Should().Contain("Тесты пишутся");
        acceptance.Should().Contain("не создавай ветку и progress-файл повторно");
        acceptance.Should().Contain("координатору");

        var implement = Content.ReadText("base/.agents/skills/implement-spec/SKILL.md");
        foreach (var value in new[]
                 {
                     "без progress-файла", "local/DEV-XXXX-NN", "status: В работе", "step: 9",
                     "review_round: 0", "last_green_commit", "одобрения плана", "падение по поведению",
                     "до реализации", "координатор"
                 })
        {
            implement.Should().Contain(value);
        }
    }

    [Fact]
    public void Spec_cycle_role_handoffs_support_manual_and_autonomous_modes()
    {
        foreach (var skill in new[] { "review-task", "address-review", "close-task" })
        {
            var text = Content.ReadText($"base/.agents/skills/{skill}/SKILL.md");
            text.Should().Contain("spec-orchestrator", skill);
            text.Should().Contain("координатор", skill);
            text.Should().Contain("Прямой запуск", skill);
        }

        Content.ReadText("base/.agents/skills/address-review/SKILL.md").Should().Contain("решает человек");
        Content.ReadText("base/.agents/skills/close-task/SKILL.md").Should().Contain("service-orchestrator");
    }

    [Fact]
    public void Spec_orchestrator_documentation_and_adr_are_consistent()
    {
        foreach (var name in new[] { "spec-execution-modes", "agent-environment-acceptance", "spec-selection" })
        {
            var adr = File.ReadAllText(Path.Combine(Root, $"docs/decisions/adr-DEV-568-{name}.md"));
            adr.Should().Contain("status: Принято");
        }

        var replacedAdr = File.ReadAllText(Path.Combine(Root, "docs/decisions/adr-DEV-568-spec-orchestrator.md"));
        replacedAdr.Should().Contain("status: \"Заменено: adr-DEV-568-agent-environment-acceptance.md\"");

        var readme = File.ReadAllText(Path.Combine(Root, "README.md"));
        readme.Should().Contain("spec-orchestrator").And.Contain("Ручной").And.Contain("Автономный");
        readme.Should().Contain("adr-DEV-568-spec-execution-modes.md");

        var guide = File.ReadAllText(Path.Combine(Root, "docs/developer-guide.md"));
        foreach (var value in new[] { "spec-orchestrator", "Тесты пишутся", "tester: нет", "current", "субагент" })
        {
            guide.Should().Contain(value);
        }

        var scenario = File.ReadAllText(Path.Combine(Root, "docs/run-scenario.md"));
        scenario.Should().Contain("## 7.").And.Contain("автономн");
        Content.ReadText("base/.agents/README.md").Should().Contain("spec-orchestrator");
    }

    [Fact]
    public void Spec_orchestrator_has_no_additional_state_or_mode_field()
    {
        foreach (var path in Content.Paths("").Where(path => path.EndsWith(".md", StringComparison.Ordinal)))
        {
            path.Should().NotEndWith("spec-progress.md");
            path.Should().NotEndWith("orchestrator-memory.md");
            var text = Content.ReadText(path);
            text.Should().NotContain("spec-progress.md", path);
            text.Should().NotContain("orchestrator-memory.md", path);
            text.Should().NotContain("coordinator-state", path);
        }
    }

    [Fact]
    public void Text_files_are_utf8_without_bom_and_lf()
    {
        foreach (var path in Content.Paths(""))
        {
            var bytes = Content.Read(path);
            bytes.Should().NotContain((byte)0, $"{path}: байт NUL, файл набора должен быть текстом");
            (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).Should().BeFalse($"{path}: BOM");
            Common.Utf8.GetString(bytes).Contains('\r').Should().BeFalse($"{path}: CRLF");
        }
    }

    [Fact]
    public void Autopilot_entry_lists_three_modes_and_keeps_direct_skills_manual()
    {
        var skill = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        skill.Should().Contain("1. Ручной");
        skill.Should().Contain("2. Автономный");
        skill.Should().Contain("3. Автопилот");
        skill.Should().Contain("Прямой вызов").And.Contain("ручн");
        skill.Should().Contain("Черновик").And.Contain("Утверждена");
    }

    [Fact]
    public void Autopilot_plan_requires_revision_roles_criteria_and_exact_git_scope()
    {
        var skill = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");
        var progress = ReadRequiredContent("base/.agents/templates/progress.md");

        foreach (var value in new[]
                 {
                     "редакц", "исполнител", "основан", "КП", "base_commit",
                     "local/", "ветк", "коммит", "squash"
                 })
        {
            skill.Should().Contain(value, "план должен позволять владельцу проверить границы полномочий");
        }

        progress.Should().Contain("## План");
        progress.Should().Contain("редакц");
        progress.Should().Contain("КП");
    }

    [Fact]
    public void Autopilot_approval_covers_listed_local_git_operations_once()
    {
        var skill = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");
        var boundaries = ReadRequiredContent("base/.agents/rules/boundaries.md");

        skill.Should().Contain("подтверждаю");
        skill.Should().Contain("локальн").And.Contain("Git");
        skill.Should().Contain("одн").And.Contain("план");
        boundaries.Should().Contain("Автопилот");
        boundaries.Should().Contain("подтверждаю");
    }

    [Fact]
    public void Autopilot_testerless_behavior_change_requires_red_then_green_evidence()
    {
        var implementation = ReadRequiredContent("base/.agents/skills/implement-spec/SKILL.md");

        implementation.Should().Contain("tester: нет");
        implementation.Should().Contain("до реализации");
        implementation.Should().Contain("пада");
        implementation.Should().Contain("зелён");
    }

    [Fact]
    public void Autopilot_review_fixes_defects_and_preserves_owner_decisions()
    {
        var review = ReadRequiredContent("base/.agents/skills/address-review/SKILL.md");
        var template = ReadRequiredContent("base/.agents/templates/review.md");

        review.Should().Contain("Автопилот");
        review.Should().Contain("дефект");
        review.Should().Contain("повторн");
        review.Should().Contain("человек");
        template.Should().Contain("проверенн").And.Contain("ревизи");
    }

    [Fact]
    public void Autopilot_limits_retries_and_restores_approved_plan()
    {
        var skill = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");
        var process = ReadRequiredContent("base/.agents/rules/process.md");

        foreach (var value in new[]
                 {
                     "двух", "попыт", "раунд", "последн", "ревизи", "base_commit",
                     "разрешен", "новой сессии"
                 })
        {
            skill.Should().Contain(value, "повторы и восстановление должны иметь проверяемые границы");
        }

        process.Should().Contain("Автопилот");
    }

    [Fact]
    public void Autopilot_handoff_keeps_owner_checks_open_and_squashes_without_commit()
    {
        var close = ReadRequiredContent("base/.agents/skills/close-task/SKILL.md");
        var git = ReadRequiredContent("base/.agents/rules/git.md");
        var report = ReadRequiredContent("base/.agents/templates/report.md");
        var progress = ReadRequiredContent("base/.agents/templates/progress.md");

        close.Should().Contain("Ожидает приёмки");
        git.Should().Contain("git merge --squash");
        git.Should().Contain("git diff --cached --exit-code");
        git.Should().Contain("git diff --exit-code");
        git.Should().Contain("SQUASH_MSG");
        report.Should().Contain("КП").And.Contain("личн");
        progress.Should().Contain("Ожидает приёмки");
    }

    [Fact]
    public void Autopilot_recovers_started_transfer_without_duplicate_squash()
    {
        var git = ReadRequiredContent("base/.agents/rules/git.md");
        var process = ReadRequiredContent("base/.agents/rules/process.md");

        git.Should().Contain("Ожидает приёмки");
        git.Should().Contain("повторн");
        git.Should().Contain("индекс");
        process.Should().Contain("Ожидает приёмки");
    }

    [Fact]
    public void Autopilot_allows_self_check_only_when_independent_review_is_not_required()
    {
        var process = ReadRequiredContent("base/.agents/rules/process.md");
        var skill = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        process.Should().Contain("9 → 11");
        process.Should().Contain("review_round: 0");
        skill.Should().Contain("самопровер");
        skill.Should().Contain("независим");
    }

    [Fact]
    public void Autopilot_parallel_work_requires_isolation_and_collected_review()
    {
        var skill = ReadRequiredContent("base/.agents/skills/spec-orchestrator/SKILL.md");

        foreach (var value in new[] { "параллельн", "изолированн", "слот", "зависим", "собранн", "ревью" })
        {
            skill.Should().Contain(value, "независимые работы должны проверяться после сборки результата");
        }
    }

    [Fact]
    public void Task_entry_does_not_require_jira_status_for_any_mode()
    {
        foreach (var path in new[]
                 {
                     "base/.agents/rules/git.md",
                     "base/.agents/skills/task-without-spec/SKILL.md",
                     "base/.agents/skills/spec-orchestrator/SKILL.md"
                 })
        {
            var text = ReadRequiredContent(path);
            text.Should().NotContain("Перед созданием ветки задачи проверь в Jira", path);
            text.Should().NotContain("Статус другой - попроси человека перевести задачу", path);
            text.Should().Contain("статус", path);
            text.Should().Contain("Jira", path);
        }
    }

    private static string ReadRequiredContent(string path)
    {
        Content.Exists(path).Should().BeTrue($"в наборе отсутствует обязательный файл {path}");
        return Content.ReadText(path);
    }

    private static void AssertDirectSkillLaunch(string document, string path)
    {
        var instructions = document.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Where(paragraph => paragraph.Contains("SKILL.md", StringComparison.Ordinal));
        instructions.Should().Contain(paragraph =>
                Regex.IsMatch(paragraph, @"агентн\w+\s+сред\w*", DocumentationOptions) &&
                Regex.IsMatch(paragraph, OpenRepository, DocumentationOptions) &&
                Regex.IsMatch(paragraph, ReadSkill, DocumentationOptions) &&
                Regex.IsMatch(paragraph, NoGlobalRegistration, DocumentationOptions),
            $"{path}: репозиторий открывается корнем в агентной среде, а навык читается из SKILL.md без глобальной регистрации");
    }

    private static void AssertDocumentationMatches(string document, string pattern, string source, string expectation)
    {
        Regex.IsMatch(document, pattern, DocumentationOptions).Should().BeTrue($"{source}: требуется {expectation}");
    }

    private static string ReadDocumentationSection(string path, string section)
    {
        var document = File.ReadAllText(Path.Combine(Root, path));
        var match = Regex.Match(document, $@"(?ms)^### {Regex.Escape(section)}\.[^\n]*\n(?<body>.*?)(?=^#{{1,3}} |\z)");
        match.Success.Should().BeTrue($"{path} § {section}: нужен отдельный ручной сценарий");
        return match.Groups["body"].Value;
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CreditInfo.AgentKit.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Не найден корень репозитория набора");
    }
}
