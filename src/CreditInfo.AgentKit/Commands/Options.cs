namespace CreditInfo.AgentKit.Commands;

internal sealed class Options
{
    public string Path { get; set; } = Directory.GetCurrentDirectory();
    public string? Profile { get; set; }
    public bool DryRun { get; set; }
    public bool Force { get; set; }

    public static Options Parse(IEnumerable<string> args)
    {
        var o = new Options();
        var queue = new Queue<string>(args);
        while (queue.Count > 0)
        {
            var a = queue.Dequeue();
            switch (a)
            {
                case "--path": o.Path = Next(queue, a); break;
                case "--profile": o.Profile = Next(queue, a); break;
                case "--dry-run": o.DryRun = true; break;
                case "--force": o.Force = true; break;
                default: throw new ArgumentException($"Неизвестный параметр: {a}");
            }
        }

        o.Path = System.IO.Path.GetFullPath(o.Path);
        return o;
    }

    private static string Next(Queue<string> q, string name) =>
        q.Count > 0 ? q.Dequeue() : throw new ArgumentException($"У параметра {name} нет значения");
}
