namespace CreditInfo.AgentKit.SolutionItems;

internal sealed class SolutionItemsChange
{
    private readonly byte[]? _content;

    public SolutionItemsChange(string fullPath, IReadOnlyList<string> added, IReadOnlyList<string> removed, byte[]? content)
    {
        FullPath = fullPath;
        Added = added;
        Removed = removed;
        _content = content;
    }

    public string FullPath { get; }
    public string FileName => Path.GetFileName(FullPath);
    public IReadOnlyList<string> Added { get; }
    public IReadOnlyList<string> Removed { get; }
    public bool HasChanges => _content is not null;

    public void Apply()
    {
        if (_content is not null)
        {
            File.WriteAllBytes(FullPath, _content);
        }
    }
}
