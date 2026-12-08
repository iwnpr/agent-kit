using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using AwesomeAssertions;
using CreditInfo.AgentKit.Commands;
using CreditInfo.AgentKit.Configuration;
using CreditInfo.AgentKit.SolutionItems;

namespace CreditInfo.AgentKit.Tests;

public class SolutionItemsTests
{
    public static TheoryData<string> Profiles => new()
    {
        { "service" },
        { "library" },
        { "legacy" },
    };

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Init_slnx_adds_exact_profile_set_with_hierarchy(string profile)
    {
        var dir = TestSupport.TempDir();
        var solution = Path.Combine(dir, "App.slnx");
        WriteWithBomAndCrlf(solution, "<Solution>\r\n</Solution>\r\n");

        var result = Init(dir, profile);

        result.Code.Should().Be(0);
        var expected = Expected(dir, profile);
        SlnxItems(solution).Should().Equal(expected);
        var text = File.ReadAllText(solution);
        text.Should().Contain("/Solution Items/.agents/rules/")
            .And.Contain("/Solution Items/.config/")
            .And.Contain("/Solution Items/.gitlab/")
            .And.Contain("/Solution Items/docs/specs/");
        text.Should().NotContain("Path=\"App.slnx\"");
        File.ReadAllBytes(solution).Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        text.Should().Contain("\r\n");
        Directory.Exists(Path.Combine(dir, "Solution Items")).Should().BeFalse();
        DotnetSlnList(solution);
    }

    [Fact]
    public void Init_sln_adds_same_set_and_solution_remains_valid()
    {
        var dir = TestSupport.TempDir();
        var solution = Path.Combine(dir, "App.sln");
        WriteWithBomAndCrlf(solution, EmptySln());

        var result = Init(dir);

        result.Code.Should().Be(0);
        var expected = Expected(dir, "service");
        SlnItems(solution).Should().Equal(expected);
        File.ReadAllBytes(solution).Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        File.ReadAllText(solution).Should().Contain("\r\n");
        DotnetSlnList(solution);
    }

    [Fact]
    public void Init_preserves_existing_sln_projects_configurations_user_items_and_csproj()
    {
        var dir = TestSupport.TempDir();
        var csproj = Path.Combine(dir, "App", "App.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(csproj)!);
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n</Project>\r\n");
        var projectBytes = File.ReadAllBytes(csproj);
        var solution = Path.Combine(dir, "App.sln");
        File.WriteAllText(solution, SlnWithUserContent());

        Init(dir).Code.Should().Be(0);

        File.ReadAllBytes(csproj).Should().Equal(projectBytes);
        var text = File.ReadAllText(solution);
        text.Should().Contain("\"App\", \"App\\App.csproj\", \"{11111111-1111-1111-1111-111111111111}\"")
            .And.Contain("Debug|Any CPU = Debug|Any CPU")
            .And.Contain("Release|Any CPU = Release|Any CPU")
            .And.Contain("README.md = README.md");
        SlnItems(solution).Count(p => p == "README.md").Should().Be(1);
        SlnItems(solution).GroupBy(p => p).Should().OnlyContain(g => g.Count() == 1);
        DotnetSlnList(solution);
    }

    [Fact]
    public void Init_preserves_existing_slnx_folder_and_user_item()
    {
        var dir = TestSupport.TempDir();
        var csproj = Path.Combine(dir, "App", "App.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(csproj)!);
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        var projectBytes = File.ReadAllBytes(csproj);
        var solution = Path.Combine(dir, "App.slnx");
        File.WriteAllText(solution, """
                                    <Solution>
                                      <Folder Name="/src/">
                                        <Project Path="App/App.csproj" />
                                      </Folder>
                                      <Folder Name="/Solution Items/">
                                        <File Path="README.md" />
                                      </Folder>
                                    </Solution>
                                    """);

        Init(dir).Code.Should().Be(0);

        File.ReadAllBytes(csproj).Should().Equal(projectBytes);
        var text = File.ReadAllText(solution);
        text.Should().Contain("<Project Path=\"App/App.csproj\" />").And.Contain("<File Path=\"README.md\" />");
        SlnxItems(solution).Should().Equal(Expected(dir, "service").Concat(["README.md"]).OrderBy(p => p, StringComparer.Ordinal));
    }

    [Fact]
    public void Missing_or_nested_solution_warns_and_does_not_block_init_or_update()
    {
        var dir = TestSupport.TempDir();
        Directory.CreateDirectory(Path.Combine(dir, "nested"));
        File.WriteAllText(Path.Combine(dir, "nested", "App.slnx"), "<Solution />");

        var init = Init(dir);
        init.Code.Should().Be(0);
        init.Output.Should().Contain("ПРЕДУПРЕЖДЕНИЕ").And.Contain("не найден");
        Directory.GetFiles(dir, "*.sln*", SearchOption.TopDirectoryOnly).Should().BeEmpty();
        Directory.Exists(Path.Combine(dir, "Solution Items")).Should().BeFalse();

        var update = Update(dir);
        update.Code.Should().Be(0);
        update.Output.Should().Contain("ПРЕДУПРЕЖДЕНИЕ");
        Directory.GetFiles(dir, "*.sln*", SearchOption.TopDirectoryOnly).Should().BeEmpty();
    }

    [Theory]
    [InlineData("multiple")]
    [InlineData("slnx")]
    [InlineData("sln")]
    public void Invalid_solution_selection_or_format_fails_before_any_writes(string scenario)
    {
        var dir = TestSupport.TempDir();
        if (scenario == "multiple")
        {
            File.WriteAllText(Path.Combine(dir, "One.slnx"), "<Solution />");
            File.WriteAllText(Path.Combine(dir, "Two.sln"), EmptySln());
        }
        else if (scenario == "slnx")
        {
            File.WriteAllText(Path.Combine(dir, "App.slnx"), "<Solution>");
        }
        else
        {
            File.WriteAllText(Path.Combine(dir, "App.sln"), "not a solution");
        }

        var before = Directory.GetFiles(dir).ToDictionary(path => path, File.ReadAllBytes);
        var result = Init(dir);

        result.Code.Should().Be(1);
        result.Output.Should().Contain(scenario == "multiple" ? "несколько решений" : "повреждено");
        File.Exists(Path.Combine(dir, ".agents", "kit.lock")).Should().BeFalse();
        File.Exists(Path.Combine(dir, "AGENTS.md")).Should().BeFalse();
        Directory.GetFiles(dir).Should().BeEquivalentTo(before.Keys);
        foreach (var (path, bytes) in before)
        {
            File.ReadAllBytes(path).Should().Equal(bytes);
        }
    }

    [Fact]
    public void Corrupted_solution_fails_update_before_writes()
    {
        var dir = TestSupport.TempDir();
        Init(dir).Code.Should().Be(0);
        var managed = Path.Combine(dir, ".agents", "rules", "git.md");
        var managedBefore = File.ReadAllBytes(managed);
        var solution = Path.Combine(dir, "App.slnx");
        File.WriteAllText(solution, "<Solution>");

        var result = Update(dir);

        result.Code.Should().Be(1);
        File.ReadAllBytes(managed).Should().Equal(managedBefore);
        File.ReadAllText(solution).Should().Be("<Solution>");
    }

    [Fact]
    public void Repeated_update_does_not_rewrite_solution()
    {
        var dir = TestSupport.TempDir();
        var solution = Path.Combine(dir, "App.slnx");
        File.WriteAllText(solution, "<Solution>\n</Solution>\n");
        Init(dir).Code.Should().Be(0);
        var before = File.ReadAllBytes(solution);

        var result = Update(dir);

        result.Code.Should().Be(0);
        result.Output.Should().Contain("изменений нет");
        File.ReadAllBytes(solution).Should().Equal(before);
    }

    [Fact]
    public void Update_restores_missing_link_and_removes_only_old_managed_link()
    {
        var dir = TestSupport.TempDir();
        var solution = Path.Combine(dir, "App.slnx");
        File.WriteAllText(solution, """
                                    <Solution>
                                      <Folder Name="/Solution Items/">
                                        <File Path="README.md" />
                                      </Folder>
                                    </Solution>
                                    """);
        Init(dir).Code.Should().Be(0);
        const string oldPath = ".agents/rules/obsolete.md";
        var expected = Expected(dir, "service");
        SolutionItemsSynchronizer.Prepare(dir, expected.Concat([oldPath]).ToList(), [], true)!.Apply();

        var lockPath = Path.Combine(dir, ".agents", "kit.lock");
        var kitLock = KitLock.Parse(File.ReadAllText(lockPath));
        kitLock.Files[oldPath] = "old";
        File.WriteAllText(lockPath, kitLock.ToJson());
        RemoveSlnxItem(solution, ".agents/rules/git.md");

        var result = Update(dir);

        result.Code.Should().Be(0);
        result.Output.Should().Contain("добавлена ссылка .agents/rules/git.md")
            .And.Contain("удалена ссылка .agents/rules/obsolete.md");
        var items = SlnxItems(solution);
        items.Should().Equal(expected.Concat(["README.md"]).OrderBy(p => p, StringComparer.Ordinal));
        items.Should().NotContain(oldPath);
    }

    [Fact]
    public void Dry_run_init_and_update_do_not_change_solution_or_kit_files()
    {
        var dir = TestSupport.TempDir();
        var solution = Path.Combine(dir, "App.slnx");
        File.WriteAllText(solution, "<Solution>\n</Solution>\n");
        var initial = File.ReadAllBytes(solution);

        var init = Init(dir, dryRun: true);

        init.Code.Should().Be(0);
        init.Output.Should().Contain("Solution Items: добавлена ссылка AGENTS.md");
        File.ReadAllBytes(solution).Should().Equal(initial);
        File.Exists(Path.Combine(dir, ".agents", "kit.lock")).Should().BeFalse();

        Init(dir).Code.Should().Be(0);
        RemoveSlnxItem(solution, ".agents/rules/git.md");
        var before = File.ReadAllBytes(solution);
        var rule = Path.Combine(dir, ".agents", "rules", "git.md");
        var ruleBefore = File.ReadAllBytes(rule);

        var update = Update(dir, dryRun: true);

        update.Code.Should().Be(0);
        update.Output.Should().Contain("добавлена ссылка .agents/rules/git.md");
        File.ReadAllBytes(solution).Should().Equal(before);
        File.ReadAllBytes(rule).Should().Equal(ruleBefore);
    }

    private static (int Code, string Output) Init(string dir, string profile = "service", bool dryRun = false) =>
        TestSupport.Run(w => InitCommand.Run(new Options { Path = dir, Profile = profile, DryRun = dryRun },
            TestSupport.Content(), w));

    private static (int Code, string Output) Update(string dir, bool dryRun = false) =>
        TestSupport.Run(w => UpdateCommand.Run(new Options { Path = dir, DryRun = dryRun }, TestSupport.Content(), w));

    private static List<string> Expected(string dir, string profile)
    {
        var content = TestSupport.Content();
        var plan = Plan.Build(content, profile, Common.KitVersion);
        return SolutionItemsSynchronizer.ExpectedPaths(plan, content, InitCommand.KeepFolders).ToList();
    }

    private static List<string> SlnxItems(string path)
    {
        var document = XDocument.Load(path);
        return document.Descendants("Folder")
            .Where(f => (f.Attribute("Name")?.Value ?? "").Trim('/').StartsWith("Solution Items", StringComparison.Ordinal))
            .Elements("File").Select(f => f.Attribute("Path")!.Value.Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal).ToList();
    }

    private static List<string> SlnItems(string path)
    {
        var result = new List<string>();
        var inItems = false;
        foreach (var line in File.ReadLines(path))
        {
            var trimmed = line.Trim();
            if (trimmed == "ProjectSection(SolutionItems) = preProject")
            {
                inItems = true;
            }
            else if (trimmed == "EndProjectSection")
            {
                inItems = false;
            }
            else if (inItems)
            {
                var equals = trimmed.IndexOf('=');
                if (equals > 0)
                {
                    result.Add(trimmed[..equals].Trim().Replace('\\', '/'));
                }
            }
        }

        return result.OrderBy(p => p, StringComparer.Ordinal).ToList();
    }

    private static void RemoveSlnxItem(string solution, string path)
    {
        var document = XDocument.Load(solution, LoadOptions.PreserveWhitespace);
        document.Descendants("File").Single(f => f.Attribute("Path")?.Value == path).Remove();
        document.Save(solution);
    }

    private static void WriteWithBomAndCrlf(string path, string text)
    {
        text = Common.NormalizeNewlines(text).Replace("\n", "\r\n", StringComparison.Ordinal);
        File.WriteAllBytes(path, new UTF8Encoding(true).GetPreamble()
            .Concat(new UTF8Encoding(false).GetBytes(text)).ToArray());
    }

    private static string EmptySln() => """
                                        Microsoft Visual Studio Solution File, Format Version 12.00
                                        # Visual Studio Version 17
                                        Global
                                        	GlobalSection(SolutionConfigurationPlatforms) = preSolution
                                        		Debug|Any CPU = Debug|Any CPU
                                        	EndGlobalSection
                                        EndGlobal
                                        """;

    private static string SlnWithUserContent() => """
                                                  Microsoft Visual Studio Solution File, Format Version 12.00
                                                  # Visual Studio Version 17
                                                  Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "App", "App\App.csproj", "{11111111-1111-1111-1111-111111111111}"
                                                  EndProject
                                                  Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "Solution Items", "Solution Items", "{22222222-2222-2222-2222-222222222222}"
                                                  	ProjectSection(SolutionItems) = preProject
                                                  		README.md = README.md
                                                  	EndProjectSection
                                                  EndProject
                                                  Global
                                                  	GlobalSection(SolutionConfigurationPlatforms) = preSolution
                                                  		Debug|Any CPU = Debug|Any CPU
                                                  		Release|Any CPU = Release|Any CPU
                                                  	EndGlobalSection
                                                  	GlobalSection(ProjectConfigurationPlatforms) = postSolution
                                                  		{11111111-1111-1111-1111-111111111111}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
                                                  		{11111111-1111-1111-1111-111111111111}.Release|Any CPU.ActiveCfg = Release|Any CPU
                                                  	EndGlobalSection
                                                  EndGlobal
                                                  """;

    private static void DotnetSlnList(string solution)
    {
        var start = new ProcessStartInfo("dotnet", $"sln \"{solution}\" list")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start)!;
        process.WaitForExit(30000).Should().BeTrue();
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.ExitCode.Should().Be(0, output);
    }
}

public class SolutionItemsFormatTests
{
    [Fact]
    public void Sln_removes_empty_managed_hierarchy_but_keeps_user_content()
    {
        var dir = TestSupport.TempDir();
        var solution = Path.Combine(dir, "App.sln");
        File.WriteAllText(solution, "Microsoft Visual Studio Solution File, Format Version 12.00\nGlobal\nEndGlobal\n");
        var expected = new[] { ".agents/rules/a.md", ".agents/rules/b.md" };
        SolutionItemsSynchronizer.Prepare(dir, expected, [], true)!.Apply();

        SolutionItemsSynchronizer.Prepare(dir, [".agents/rules/a.md"], [".agents/rules/b.md"], true)!.Apply();
        var text = File.ReadAllText(solution);
        text.Should().Contain(".agents\\rules\\a.md").And.NotContain(".agents\\rules\\b.md");
        text.Should().Contain("\"rules\"");

        SolutionItemsSynchronizer.Prepare(dir, [], [".agents/rules/a.md"], true)!.Apply();
        text = File.ReadAllText(solution);
        text.Should().NotContain("\".agents\"").And.NotContain("\"rules\"");
        text.Should().Contain("\"Solution Items\"");
    }
}
