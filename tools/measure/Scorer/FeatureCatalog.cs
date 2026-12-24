using System.Text.Json;

namespace Measure.Scorer;

internal sealed record Feature(
    string Id,
    string Title,
    IReadOnlyList<string> AcceptanceCriteria,
    IReadOnlyList<string> AllowedPaths,
    bool Passes);

/// <summary>Reads the features from the repository's features.json.</summary>
internal static class FeatureCatalog
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<Feature> Parse(string json)
    {
        var file = JsonSerializer.Deserialize<FeaturesFile>(json, Options)
            ?? throw new JsonException("features.json is empty.");
        return file.Features ?? throw new JsonException("features.json has no \"features\" array.");
    }

    public static Feature? Find(string json, string id) =>
        Parse(json).FirstOrDefault(feature => feature.Id == id);

    private sealed record FeaturesFile(IReadOnlyList<Feature>? Features);
}
