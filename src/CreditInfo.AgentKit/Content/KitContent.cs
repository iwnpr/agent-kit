using System.Reflection;

namespace CreditInfo.AgentKit.Content;

/// <summary>Содержимое набора: файлы из папки content/, вшитые в пакет (или прочитанные с диска в тестах).</summary>
internal sealed class KitContent
{
    private const string Prefix = "content/";
    private readonly SortedDictionary<string, Func<byte[]>> _files = new(StringComparer.Ordinal);

    public static KitContent Embedded()
    {
        var assembly = typeof(KitContent).Assembly;
        var content = new KitContent();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            var normalized = name.Replace('\\', '/');
            if (!normalized.StartsWith(Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var resource = name;
            content._files[normalized[Prefix.Length..]] = () => ReadResource(assembly, resource);
        }

        return content;
    }

    public static KitContent FromDirectory(string directory)
    {
        var content = new KitContent();
        var root = Path.GetFullPath(directory);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.EndsWith(".DS_Store", StringComparison.Ordinal))
            {
                continue;
            }

            var full = file;
            content._files[relative] = () => File.ReadAllBytes(full);
        }

        return content;
    }

    /// <summary>Пути файлов под префиксом, относительно префикса.</summary>
    public IEnumerable<string> Paths(string prefix) =>
        _files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Select(k => k[prefix.Length..]);

    public bool Exists(string path) => _files.ContainsKey(path);

    public byte[] Read(string path) =>
        _files.TryGetValue(path, out var read)
            ? read()
            : throw new FileNotFoundException($"В наборе нет файла content/{path}");

    public string ReadText(string path) => Common.Utf8.GetString(Read(path));

    private static byte[] ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException(name);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
