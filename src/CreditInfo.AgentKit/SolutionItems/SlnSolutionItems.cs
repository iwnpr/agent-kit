using System.Text.RegularExpressions;

namespace CreditInfo.AgentKit.SolutionItems;

internal static class SlnSolutionItems
{
    private const string RootFolder = "Solution Items";
    private const string SolutionFolderType = "2150E333-8FDC-42A3-9474-1A3956D46DE8";

    private static readonly Regex ProjectRegex = new(
        "^Project\\(\"\\{(?<type>[0-9A-Fa-f-]+)\\}\"\\)\\s*=\\s*\"(?<name>[^\"]*)\",\\s*\"(?<path>[^\"]*)\",\\s*\"\\{(?<id>[0-9A-Fa-f-]+)\\}\"\\s*$",
        RegexOptions.CultureInvariant);

    private static readonly Regex NestedRegex = new(
        "^\\s*\\{(?<child>[0-9A-Fa-f-]+)\\}\\s*=\\s*\\{(?<parent>[0-9A-Fa-f-]+)\\}\\s*$",
        RegexOptions.CultureInvariant);

    public static SolutionItemsChange Edit(string path, SolutionText source, IReadOnlyCollection<string> expected,
        IReadOnlyCollection<string> obsolete)
    {
        var editor = new Editor(path, source);
        var removed = new List<string>();
        foreach (var itemPath in obsolete.Where(p => !expected.Contains(p)).OrderBy(p => p, StringComparer.Ordinal))
        {
            if (editor.Remove(itemPath))
            {
                removed.Add(itemPath);
            }
        }

        editor.RemoveEmptyFolders(removed);

        var added = new List<string>();
        foreach (var itemPath in expected.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (editor.Add(itemPath))
            {
                added.Add(itemPath);
            }
        }

        return new SolutionItemsChange(path, added, removed,
            added.Count == 0 && removed.Count == 0 ? null : source.Render(editor.Text));
    }

    private sealed class Editor
    {
        private readonly string _path;
        private readonly List<string> _lines;

        public Editor(string path, SolutionText source)
        {
            _path = path;
            _lines = Regex.Split(source.Text, "\r\n|\n|\r").ToList();
            Parse();
        }

        public string Text => string.Join("\n", _lines);

        public bool Remove(string path)
        {
            var document = Parse();
            var items = document.Folders.Where(f => IsUnderRoot(document, f))
                .SelectMany(f => f.Items)
                .Where(i => NormalizePath(i.Path) == path)
                .Select(i => i.Line)
                .OrderByDescending(i => i)
                .ToList();
            foreach (var line in items)
            {
                _lines.RemoveAt(line);
            }

            return items.Count > 0;
        }

        public bool Add(string path)
        {
            var document = Parse();
            if (document.Folders.Where(f => IsUnderRoot(document, f)).SelectMany(f => f.Items)
                .Any(i => NormalizePath(i.Path) == path))
            {
                return false;
            }

            var separator = path.LastIndexOf('/');
            var folder = EnsureRoot(document);
            if (separator >= 0)
            {
                foreach (var name in path[..separator].Split('/'))
                {
                    document = Parse();
                    folder = FindChild(document, folder.Id, name) ?? CreateFolder(name, folder.Id);
                }
            }

            document = Parse();
            folder = document.Folders.Single(f => f.Id == folder.Id);
            var solutionPath = path.Replace('/', '\\');
            if (folder.SectionStart >= 0)
            {
                _lines.Insert(folder.SectionEnd, $"\t\t{solutionPath} = {solutionPath}");
            }
            else
            {
                _lines.InsertRange(folder.EndProject, new[]
                {
                    "\tProjectSection(SolutionItems) = preProject",
                    $"\t\t{solutionPath} = {solutionPath}",
                    "\tEndProjectSection",
                });
            }

            return true;
        }

        public void RemoveEmptyFolders(IReadOnlyCollection<string> removed)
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

            foreach (var candidate in candidates.OrderByDescending(c => c.Count(ch => ch == '/')).ThenBy(c => c, StringComparer.Ordinal))
            {
                while (true)
                {
                    var document = Parse();
                    var folder = document.Folders.FirstOrDefault(f => IsUnderRoot(document, f) &&
                        FolderPath(document, f).Equals(candidate, StringComparison.OrdinalIgnoreCase));
                    if (folder is null || folder.Items.Count > 0 || document.Parents.Values.Contains(folder.Id) ||
                        HasUserContent(folder))
                    {
                        break;
                    }

                    _lines.RemoveRange(folder.ProjectStart, folder.EndProject - folder.ProjectStart + 1);
                    document = Parse();
                    var nested = NestedLine(document, folder.Id);
                    if (nested >= 0)
                    {
                        _lines.RemoveAt(nested);
                    }
                }
            }
        }

        private Folder EnsureRoot(Document document)
        {
            return document.Folders.FirstOrDefault(f => !document.Parents.ContainsKey(f.Id) &&
                       f.Name.Equals(RootFolder, StringComparison.OrdinalIgnoreCase))
                   ?? CreateFolder(RootFolder, null);
        }

        private Folder CreateFolder(string name, Guid? parent)
        {
            var document = Parse();
            var id = Guid.NewGuid();
            var idText = id.ToString("B").ToUpperInvariant();
            var block = new List<string>
            {
                $"Project(\"{{{SolutionFolderType}}}\") = \"{name}\", \"{name}\", \"{idText}\"",
                "EndProject",
            };
            _lines.InsertRange(document.GlobalStart, block);

            if (parent.HasValue)
            {
                document = Parse();
                var mapping = $"\t\t{idText} = {parent.Value.ToString("B").ToUpperInvariant()}";
                if (document.NestedStart >= 0)
                {
                    _lines.Insert(document.NestedEnd, mapping);
                }
                else
                {
                    _lines.InsertRange(document.EndGlobal, new[]
                    {
                        "\tGlobalSection(NestedProjects) = preSolution",
                        mapping,
                        "\tEndGlobalSection",
                    });
                }
            }

            return new Folder(id, name, -1, -1);
        }

        private int NestedLine(Document document, Guid child)
        {
            if (document.NestedStart < 0)
            {
                return -1;
            }

            for (var i = document.NestedStart + 1; i < document.NestedEnd; i++)
            {
                var match = NestedRegex.Match(_lines[i]);
                if (match.Success && Guid.Parse(match.Groups["child"].Value) == child)
                {
                    return i;
                }
            }

            return -1;
        }

        private static Folder? FindChild(Document document, Guid parent, string name) =>
            document.Folders.FirstOrDefault(f => document.Parents.TryGetValue(f.Id, out var p) && p == parent &&
                f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        private static string FolderPath(Document document, Folder folder)
        {
            var names = new List<string>();
            var current = folder;
            while (true)
            {
                names.Add(current.Name);
                if (!document.Parents.TryGetValue(current.Id, out var parentId))
                {
                    break;
                }

                current = document.Folders.Single(f => f.Id == parentId);
            }

            names.Reverse();
            return string.Join('/', names);
        }

        private static bool IsUnderRoot(Document document, Folder folder)
        {
            var current = folder;
            while (true)
            {
                if (current.Name.Equals(RootFolder, StringComparison.OrdinalIgnoreCase) &&
                    !document.Parents.ContainsKey(current.Id))
                {
                    return true;
                }

                if (!document.Parents.TryGetValue(current.Id, out var parentId))
                {
                    return false;
                }

                var parent = document.Folders.SingleOrDefault(f => f.Id == parentId);
                if (parent is null)
                {
                    return false;
                }

                current = parent;
            }
        }

        private bool HasUserContent(Folder folder)
        {
            for (var i = folder.ProjectStart + 1; i < folder.EndProject; i++)
            {
                var line = _lines[i].Trim();
                if (line.Length == 0 || line == "ProjectSection(SolutionItems) = preProject" ||
                    line == "EndProjectSection")
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private Document Parse()
        {
            if (_lines.Count == 0 || !_lines[0].StartsWith("Microsoft Visual Studio Solution File, Format Version ",
                    StringComparison.Ordinal))
            {
                throw Invalid("отсутствует заголовок");
            }

            var globalStart = _lines.FindIndex(l => l.Trim() == "Global");
            var endGlobal = _lines.FindIndex(l => l.Trim() == "EndGlobal");
            if (globalStart < 0 || endGlobal < globalStart)
            {
                throw Invalid("отсутствует блок Global");
            }

            var folders = new List<Folder>();
            for (var i = 0; i < globalStart; i++)
            {
                if (!_lines[i].StartsWith("Project(", StringComparison.Ordinal))
                {
                    continue;
                }

                var match = ProjectRegex.Match(_lines[i]);
                if (!match.Success || !Guid.TryParse(match.Groups["id"].Value, out var id) ||
                    !Guid.TryParse(match.Groups["type"].Value, out var type))
                {
                    throw Invalid($"не удалось разобрать строку {i + 1}");
                }

                var end = _lines.FindIndex(i + 1, globalStart - i - 1, l => l.Trim() == "EndProject");
                if (end < 0)
                {
                    throw Invalid($"не закрыт проект, начинающийся в строке {i + 1}");
                }

                if (type.ToString().Equals(SolutionFolderType, StringComparison.OrdinalIgnoreCase))
                {
                    var folder = new Folder(id, match.Groups["name"].Value, i, end);
                    for (var j = i + 1; j < end; j++)
                    {
                        if (_lines[j].Trim() == "ProjectSection(SolutionItems) = preProject")
                        {
                            folder.SectionStart = j;
                            var sectionEnd = _lines.FindIndex(j + 1, end - j - 1, l => l.Trim() == "EndProjectSection");
                            if (sectionEnd < 0)
                            {
                                throw Invalid($"не закрыт ProjectSection в строке {j + 1}");
                            }

                            folder.SectionEnd = sectionEnd;
                            for (var k = j + 1; k < sectionEnd; k++)
                            {
                                var equals = _lines[k].IndexOf('=');
                                if (equals > 0)
                                {
                                    folder.Items.Add(new Item(_lines[k][..equals].Trim(), k));
                                }
                            }

                            break;
                        }
                    }

                    folders.Add(folder);
                }

                i = end;
            }

            var parents = new Dictionary<Guid, Guid>();
            var nestedStart = _lines.FindIndex(globalStart + 1, endGlobal - globalStart - 1,
                l => l.Trim() == "GlobalSection(NestedProjects) = preSolution");
            var nestedEnd = -1;
            if (nestedStart >= 0)
            {
                nestedEnd = _lines.FindIndex(nestedStart + 1, endGlobal - nestedStart - 1,
                    l => l.Trim() == "EndGlobalSection");
                if (nestedEnd < 0)
                {
                    throw Invalid("не закрыт GlobalSection(NestedProjects)");
                }

                for (var i = nestedStart + 1; i < nestedEnd; i++)
                {
                    var match = NestedRegex.Match(_lines[i]);
                    if (match.Success)
                    {
                        parents[Guid.Parse(match.Groups["child"].Value)] = Guid.Parse(match.Groups["parent"].Value);
                    }
                }
            }

            return new Document(folders, parents, globalStart, endGlobal, nestedStart, nestedEnd);
        }

        private InvalidDataException Invalid(string reason) =>
            new($"Решение {Path.GetFileName(_path)} повреждено или имеет неподдерживаемый формат .sln: {reason}.");
    }

    private sealed class Document
    {
        public Document(List<Folder> folders, Dictionary<Guid, Guid> parents, int globalStart, int endGlobal,
            int nestedStart, int nestedEnd)
        {
            Folders = folders;
            Parents = parents;
            GlobalStart = globalStart;
            EndGlobal = endGlobal;
            NestedStart = nestedStart;
            NestedEnd = nestedEnd;
        }

        public List<Folder> Folders { get; }
        public Dictionary<Guid, Guid> Parents { get; }
        public int GlobalStart { get; }
        public int EndGlobal { get; }
        public int NestedStart { get; }
        public int NestedEnd { get; }
    }

    private sealed class Folder
    {
        public Folder(Guid id, string name, int projectStart, int endProject)
        {
            Id = id;
            Name = name;
            ProjectStart = projectStart;
            EndProject = endProject;
        }

        public Guid Id { get; }
        public string Name { get; }
        public int ProjectStart { get; }
        public int EndProject { get; }
        public int SectionStart { get; set; } = -1;
        public int SectionEnd { get; set; } = -1;
        public List<Item> Items { get; } = new();
    }

    private sealed record Item(string Path, int Line);

    private static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }
}
