using System.Text.Json.Nodes;
using CreditInfo.AgentKit.Rendering;

namespace CreditInfo.AgentKit.Commands;

internal static class Shared
{
    public static string? ReadIfExists(string root, string relative)
    {
        var full = Common.FullPath(root, relative);
        return File.Exists(full) ? Common.Utf8.GetString(File.ReadAllBytes(full)) : null;
    }

    public static string? PinnedVersion(string root)
    {
        var text = ReadIfExists(root, Common.ToolManifestPath);
        if (text is null)
        {
            return null;
        }

        var tools = JsonNode.Parse(text)?["tools"]?.AsObject();
        if (tools is null)
        {
            return null;
        }

        foreach (var (name, node) in tools)
        {
            if (string.Equals(name, Common.ToolPackageId, StringComparison.OrdinalIgnoreCase))
            {
                return node?["version"]?.GetValue<string>();
            }
        }

        return null;
    }

    public static void Pin(string root, string version)
    {
        var text = ReadIfExists(root, Common.ToolManifestPath);
        var manifest = text is null ? new JsonObject { ["version"] = 1, ["isRoot"] = true } : JsonNode.Parse(text)!.AsObject();
        var tools = manifest["tools"]?.AsObject();
        var attach = tools is null;
        tools ??= new JsonObject();
        foreach (var key in tools.Select(t => t.Key).Where(k => string.Equals(k, Common.ToolPackageId, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            tools.Remove(key);
        }

        tools[Common.ToolPackageId] = new JsonObject
        {
            ["version"] = version,
            ["commands"] = new JsonArray("agent-kit"),
            ["rollForward"] = false,
        };
        if (attach)
        {
            manifest["tools"] = tools;
        }

        Common.WriteFile(root, Common.ToolManifestPath,
            Common.Text(manifest.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n"));
    }

    public static string BlockHash(string agentsMd) =>
        Common.Sha256(AgentsMd.ExtractBlock(agentsMd) ?? "");

    public static int Compare(string a, string b)
    {
        static Version Parse(string v)
        {
            var core = v.Split('-')[0];
            return Version.TryParse(core, out var r) ? r : new Version(0, 0);
        }

        return Parse(a).CompareTo(Parse(b));
    }
}
