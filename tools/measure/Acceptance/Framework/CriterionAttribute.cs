namespace Measure.Acceptance;

/// <summary>
/// Marks a test as acceptance criterion <paramref name="number"/> of <paramref name="feature"/> (for example <c>[Criterion("F2", 4)]</c>).
/// The feature id is the test category, so <c>--filter TestCategory=F2</c> runs one feature. Framework types are written with global::
/// (see LateFeeCriteria).
/// </summary>
[global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = false)]
public sealed class CriterionAttribute(string feature, int number) : global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategoryBaseAttribute
{
    public string Feature { get; } = feature;

    public int Number { get; } = number;

    public override global::System.Collections.Generic.IList<string> TestCategories => [Feature];
}
