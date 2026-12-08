using AwesomeAssertions;

namespace CreditInfo.AgentKit.Tests;

public class UnitTests
{
    [Theory]
    [InlineData(".agents/skills/x/**", ".agents/skills/x/SKILL.md", true)]
    [InlineData(".agents/skills/x/**", ".agents/skills/y/SKILL.md", false)]
    [InlineData(".agents/templates/*.md", ".agents/templates/a.md", true)]
    [InlineData(".agents/templates/*.md", ".agents/templates/sub/a.md", false)]
    public void Glob_matches(string pattern, string path, bool expected) =>
        Common.GlobMatch(pattern, path).Should().Be(expected);

    [Fact]
    public void Content_sha256_ignores_crlf_but_not_lone_cr()
    {
        var lf = Common.ContentSha256("a\nb"u8.ToArray());

        Common.ContentSha256("a\r\nb"u8.ToArray()).Should().Be(lf);
        Common.ContentSha256("a\rb"u8.ToArray()).Should().NotBe(lf);
    }

    [Fact]
    public void Header_is_parsed()
    {
        var h = Common.ReadHeader("---\nname: a\nwhen: когда: нужно\n---\n# t");
        h["name"].Should().Be("a");
        h["when"].Should().Be("когда: нужно");
    }

    [Fact]
    public void Routing_escapes_pipe_and_sorts()
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [".agents/rules/b.md"] = Common.Text("---\nwhen: x | y\n---\n"),
            [".agents/rules/a.md"] = Common.Text("---\nwhen: z\n---\n"),
        };

        var table = CreditInfo.AgentKit.Rendering.AgentsMd.RenderRouting(files);

        table.Should().Contain("| x \\| y | `.agents/rules/b.md` |");
        table.IndexOf("a.md", StringComparison.Ordinal).Should()
            .BeLessThan(table.IndexOf("b.md", StringComparison.Ordinal));
    }
}
