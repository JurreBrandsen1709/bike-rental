using System.Text.Json;

namespace Measure.Scorer;

internal sealed record Feature(
    string Id,
    string Title,
    IReadOnlyList<string> AcceptanceCriteria,
    IReadOnlyList<string> AllowedPaths,
    bool Passes);

/// <summary>Reads the features from a features.json. A file the scorer cannot use is a <see cref="ScorerException"/> that says why.</summary>
internal static class FeatureCatalog
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<Feature> Parse(string json)
    {
        FeaturesFile? file;
        try
        {
            file = JsonSerializer.Deserialize<FeaturesFile>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new ScorerException("features.json is not valid JSON: " + ex.Message);
        }

        var features = file?.Features ?? throw new ScorerException("features.json has no \"features\" array.");
        return [.. features.Select(Validate)];
    }

    public static Feature? Find(string json, string id) =>
        Parse(json).FirstOrDefault(feature => feature.Id == id);

    // System.Text.Json leaves a missing property null even when the type says it cannot be.
    private static Feature Validate(Feature? feature, int index)
    {
        if (feature is null)
        {
            throw new ScorerException($"features.json: feature {index + 1} is null.");
        }

        var name = feature.Id is null ? $"feature {index + 1}" : $"feature {feature.Id}";
        Require(feature.Id, "id", name);
        Require(feature.AcceptanceCriteria, "acceptanceCriteria", name);
        Require(feature.AllowedPaths, "allowedPaths", name);
        return feature.Title is null ? feature with { Title = string.Empty } : feature;
    }

    private static void Require(object? value, string field, string feature)
    {
        if (value is null)
        {
            throw new ScorerException($"features.json: {feature} has no \"{field}\".");
        }
    }

    private sealed record FeaturesFile(IReadOnlyList<Feature?>? Features);
}
