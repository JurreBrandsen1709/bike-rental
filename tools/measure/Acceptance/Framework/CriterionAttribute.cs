namespace Measure.Acceptance;

/// <summary>
/// Marks a test as acceptance criterion <paramref name="number"/> of <paramref name="feature"/> (for example <c>[Criterion("F2", 4)]</c>).
/// The feature id is the test category, so <c>--filter TestCategory=F2</c> runs one feature.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class CriterionAttribute(string feature, int number) : TestCategoryBaseAttribute
{
    public string Feature { get; } = feature;

    public int Number { get; } = number;

    public override IList<string> TestCategories => [Feature];
}
