using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CreditInfo.AgentKit;

internal static class Common
{
    public static readonly UTF8Encoding Utf8 = new(false);

    public const string LockPath = ".agents/kit.lock";
    public const string ConfigPath = ".agents/config.yaml";
    public const string LocalForbiddenPath = ".agents/forbidden-files.local";
    public const string ForbiddenPath = ".agents/forbidden-files";
    public const string ToolManifestPath = ".config/dotnet-tools.json";
    public const string ToolPackageId = "creditinfo.agentkit";

    public static string KitVersion { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var info = typeof(Common).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = info.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? info[..plus] : info;
    }

    public static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>
    /// Сумма файла набора. Пары 0D 0A заменяются на 0A до хеширования, поэтому CRLF, который git
    /// подставляет при checkout на Windows (core.autocrlf), не считается правкой файла.
    /// Одиночный 0D остаётся как есть.
    /// </summary>
    public static string ContentSha256(byte[] data)
    {
        var normalized = new List<byte>(data.Length);
        for (var i = 0; i < data.Length; i++)
        {
            var isCrBeforeLf = data[i] == 0x0D && i + 1 < data.Length && data[i + 1] == 0x0A;
            if (!isCrBeforeLf)
            {
                normalized.Add(data[i]);
            }
        }

        return Sha256(normalized.ToArray());
    }

    public static string Sha256(string text) => Sha256(Utf8.GetBytes(text));

    public static string NormalizeNewlines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Значения полей из заголовка файла между строками ---.</summary>
    public static Dictionary<string, string> ReadHeader(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = NormalizeNewlines(text).Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != "---")
        {
            return result;
        }

        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Trim() == "---")
            {
                break;
            }

            var colon = lines[i].IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || char.IsWhiteSpace(lines[i][0]))
            {
                continue;
            }

            var key = lines[i][..colon].Trim();
            var value = lines[i][(colon + 1)..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            result[key] = value;
        }

        return result;
    }

    /// <summary>Маска вида .agents/skills/x/** : ** - любая глубина, * - внутри сегмента.</summary>
    public static bool GlobMatch(string pattern, string path)
    {
        var regex = "^" + Regex.Escape(pattern)
            .Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(path, regex, RegexOptions.CultureInvariant);
    }

    public static string FullPath(string root, string relative) =>
        Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    public static void WriteFile(string root, string relative, byte[] data)
    {
        var full = FullPath(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }

    public static byte[] Text(string text) => Utf8.GetBytes(NormalizeNewlines(text));
}
