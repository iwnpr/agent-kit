using System.Text.Json;
using System.Text.Json.Serialization;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace CreditInfo.AgentKit.Configuration;

internal sealed class KitConfig
{
    public string Profile { get; set; } = "service";
    public Dictionary<string, string> Paths { get; set; } = new();
    public Dictionary<string, string> Commands { get; set; } = new();
    public EnforcementConfig Enforcement { get; set; } = new();

    public static KitConfig Parse(string yaml) =>
        new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build()
            .Deserialize<KitConfig>(yaml) ?? new KitConfig();
}

internal sealed class EnforcementConfig
{
    /// <summary>off | warn | block</summary>
    public string Check { get; set; } = "warn";
}

internal sealed class ProfileDefinition
{
    public string Description { get; set; } = "";
    public List<string> Exclude { get; set; } = [];

    public static ProfileDefinition Parse(string yaml) =>
        new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build()
            .Deserialize<ProfileDefinition>(yaml) ?? new ProfileDefinition();
}

internal sealed class KitLock
{
    public string Version { get; set; } = "";
    public string Profile { get; set; } = "";
    public string AgentsBlockSha256 { get; set; } = "";

    public SortedDictionary<string, string> Files { get; set; } = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options) + "\n";

    public static KitLock Parse(string json) =>
        JsonSerializer.Deserialize<KitLock>(json, Options) ?? throw new InvalidDataException("kit.lock пуст");
}
