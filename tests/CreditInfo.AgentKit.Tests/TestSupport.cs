using CreditInfo.AgentKit.Content;

namespace CreditInfo.AgentKit.Tests;

internal static class TestSupport
{
    public static string RepoRoot { get; } = FindRoot();

    public static KitContent Content() => KitContent.FromDirectory(Path.Combine(RepoRoot, "content"));

    public static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "agent-kit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static (int Code, string Output) Run(Func<TextWriter, int> action)
    {
        var writer = new StringWriter();
        return (action(writer), writer.ToString());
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
