using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CreditInfo.AgentKit.SolutionItems;

internal static class SlnxSolutionItems
{
    private const string RootFolder = "Solution Items";

    public static SolutionItemsChange Edit(string path, SolutionText source, IReadOnlyCollection<string> expected,
        IReadOnlyCollection<string> obsolete)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(source.Text, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException e)
        {
            throw new InvalidDataException($"Решение {Path.GetFileName(path)} повреждено: {e.Message}", e);
        }

        if (document.Root is null || document.Root.Name.LocalName != "Solution")
        {
            throw new InvalidDataException($"Решение {Path.GetFileName(path)} имеет неподдерживаемый формат .slnx.");
        }

        var added = new List<string>();
        var removed = new List<string>();
        var rootFolders = RootFolders(document).ToList();

        foreach (var item in rootFolders.SelectMany(f => f.Elements("File")).ToList())
        {
            var itemPath = NormalizePath(item.Attribute("Path")?.Value ?? "");
            if (itemPath.Length > 0 && obsolete.Contains(itemPath) && !expected.Contains(itemPath))
            {
                item.Remove();
                removed.Add(itemPath);
            }
        }

        foreach (var itemPath in expected.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (RootFolders(document).SelectMany(f => f.Elements("File"))
                .Any(f => NormalizePath(f.Attribute("Path")?.Value ?? "") == itemPath))
            {
                continue;
            }

            var separator = itemPath.LastIndexOf('/');
            var folderPath = separator < 0 ? RootFolder : $"{RootFolder}/{itemPath[..separator]}";
            var folder = FindFolder(document, folderPath) ?? CreateFolder(document, folderPath);
            AddElement(folder, new XElement("File", new XAttribute("Path", itemPath)), source.NewLine);
            added.Add(itemPath);
        }

        if (removed.Count > 0)
        {
            RemoveEmptyFolders(document, removed);
        }

        added.Sort(StringComparer.Ordinal);
        removed.Sort(StringComparer.Ordinal);
        if (added.Count == 0 && removed.Count == 0)
        {
            return new SolutionItemsChange(path, added, removed, null);
        }

        using var writer = new EncodingStringWriter(CultureInfo.InvariantCulture, source.Encoding);
        var settings = new XmlWriterSettings
        {
            OmitXmlDeclaration = document.Declaration is null,
            Indent = false,
            NewLineHandling = NewLineHandling.None,
        };
        using (var xmlWriter = XmlWriter.Create(writer, settings))
        {
            document.Save(xmlWriter);
        }

        return new SolutionItemsChange(path, added, removed, source.Render(writer.ToString()));
    }

    private static IEnumerable<XElement> RootFolders(XDocument document) =>
        document.Descendants("Folder").Where(f =>
        {
            var key = FolderKey(f.Attribute("Name")?.Value ?? "");
            return key.Equals(RootFolder, StringComparison.OrdinalIgnoreCase) ||
                   key.StartsWith(RootFolder + "/", StringComparison.OrdinalIgnoreCase);
        });

    private static XElement? FindFolder(XDocument document, string path) =>
        document.Descendants("Folder").FirstOrDefault(f =>
            FolderKey(f.Attribute("Name")?.Value ?? "").Equals(path, StringComparison.OrdinalIgnoreCase));

    private static XElement CreateFolder(XDocument document, string path)
    {
        var folder = new XElement("Folder", new XAttribute("Name", "/" + path + "/"));
        AddElement(document.Root!, folder, document.Root!.Nodes().OfType<XText>().FirstOrDefault()?.Value.Contains("\r\n") == true
            ? "\r\n"
            : "\n");
        return folder;
    }

    private static void AddElement(XElement parent, XElement element, string newLine)
    {
        var depth = parent.AncestorsAndSelf().Count(a => a.Name.LocalName is "Solution" or "Folder");
        var parentIndent = new string(' ', Math.Max(0, depth - 1) * 2);
        var childIndent = parentIndent + "  ";
        if (parent.LastNode is XText closing && string.IsNullOrWhiteSpace(closing.Value))
        {
            closing.AddBeforeSelf(new XText(newLine + childIndent), element);
            return;
        }

        if (parent.Nodes().Any())
        {
            parent.Add(element);
            return;
        }

        parent.Add(new XText(newLine + childIndent), element, new XText(newLine + parentIndent));
    }

    private static void RemoveEmptyFolders(XDocument document, IReadOnlyCollection<string> removed)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in removed)
        {
            var separator = path.LastIndexOf('/');
            while (separator > 0)
            {
                candidates.Add($"{RootFolder}/{path[..separator]}");
                separator = path.LastIndexOf('/', separator - 1);
            }
        }

        foreach (var folder in RootFolders(document).OrderByDescending(f => FolderKey(f.Attribute("Name")?.Value ?? "").Length).ToList())
        {
            var key = FolderKey(folder.Attribute("Name")?.Value ?? "");
            if (!key.Equals(RootFolder, StringComparison.OrdinalIgnoreCase) && candidates.Contains(key) &&
                !folder.Elements().Any())
            {
                folder.Remove();
            }
        }
    }

    private static string FolderKey(string name) => name.Replace('\\', '/').Trim('/');

    private static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }

    private sealed class EncodingStringWriter : StringWriter
    {
        public EncodingStringWriter(IFormatProvider formatProvider, Encoding encoding) : base(formatProvider)
        {
            Encoding = encoding;
        }

        public override Encoding Encoding { get; }
    }
}
