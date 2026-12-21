using PenForLang.Core.Config;

namespace PenForLang.Core.Tests;

/// <summary>T1.17: <see cref="ExperimentResolver"/> на примере из ARCHITECTURE.md §3.6 (A21; М §12.2 H2b, H5).</summary>
public class ExperimentResolverTests
{
    private const string Conditions = """
        [
          { "id": "H2b.doubleOnlyAfterL1", "overrides": { "feedback.showCyrillicDoubleOnIntro": false } },
          { "id": "H5.instantCueOn",       "overrides": { "feedback.instantCues": true } },
          { "id": "H5.instantCueOff",      "overrides": { "feedback.instantCues": false } }
        ]
        """;

    private const string Assignments = """
        [
          { "profile": "*", "items": ["letter/zaner-bloser/t", "letter/zaner-bloser/p"], "condition": "H2b.doubleOnlyAfterL1", "from": "2026-11-02" },
          { "profile": 1,   "items": ["letter/zaner-bloser/o", "letter/zaner-bloser/a"], "condition": "H5.instantCueOn", "from": "2026-11-09" }
        ]
        """;

    private static readonly ExperimentResolver Resolver = ExperimentResolver.Parse(Conditions, Assignments);

    public static TheoryData<long, string, string, string, string> Cases => new()
    {
        // profile, item, date, ожидаемые id (через ;), ожидаемые переопределения (ключ=значение через ;)
        { 5, "letter/zaner-bloser/t", "2026-11-02", "H2b.doubleOnlyAfterL1", "feedback.showCyrillicDoubleOnIntro=false" },   // «*» подходит любому профилю; from включительно
        { 5, "letter/zaner-bloser/t", "2026-11-01", string.Empty, string.Empty },                                              // за день до from
        { 1, "letter/zaner-bloser/p", "2027-03-01", "H2b.doubleOnlyAfterL1", "feedback.showCyrillicDoubleOnIntro=false" },    // сколько угодно позже
        { 5, "letter/zaner-bloser/o", "2026-12-01", string.Empty, string.Empty },                                              // условие только для профиля 1
        { 1, "letter/zaner-bloser/o", "2026-11-09", "H5.instantCueOn", "feedback.instantCues=true" },                          // профиль 1, день from
        { 1, "letter/zaner-bloser/a", "2026-11-08", string.Empty, string.Empty },                                              // раньше from
        { 1, "letter/zaner-bloser/x", "2026-12-01", string.Empty, string.Empty },                                              // элемента нет в items
        { 1, "word/cat", "2026-12-01", string.Empty, string.Empty },                                                           // другой вид элемента
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Resolve_returns_the_conditions_for_profile_item_and_date(long profile, string item, string date, string expectedIds, string expectedOverrides)
    {
        ExperimentConditions result = Resolver.Resolve(profile, new ItemId(item), DateOnly.ParseExact(date, "yyyy-MM-dd"));

        Assert.Equal(expectedIds.Length == 0 ? [] : expectedIds.Split(';'), result.Ids);
        string[] actual = [.. result.Overrides.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)];
        Assert.Equal(expectedOverrides.Length == 0 ? [] : expectedOverrides.Split(';'), actual);
    }

    [Fact]
    public void No_match_returns_the_shared_None_value_and_empty_resolver_resolves_nothing()
    {
        Assert.Same(ExperimentConditions.None, Resolver.Resolve(9, new ItemId("word/cat"), new DateOnly(2030, 1, 1)));
        Assert.Same(ExperimentConditions.None, ExperimentResolver.Empty.Resolve(1, new ItemId("letter/zaner-bloser/t"), new DateOnly(2030, 1, 1)));
        Assert.Same(ExperimentResolver.Empty, ExperimentResolver.FromSnapshot(ConfigSnapshot.FromRawValues(new Dictionary<string, string>())));
    }

    [Fact]
    public void Several_assignments_apply_in_file_order_without_repeating_ids()
    {
        var resolver = ExperimentResolver.Parse(
            Conditions,
            """
            [
              { "profile": "*", "items": ["letter/zaner-bloser/t"], "condition": "H2b.doubleOnlyAfterL1", "from": "2026-11-02" },
              { "profile": 1,   "items": ["letter/zaner-bloser/t"], "condition": "H5.instantCueOn", "from": "2026-11-02" },
              { "profile": "*", "items": ["letter/zaner-bloser/t"], "condition": "H2b.doubleOnlyAfterL1", "from": "2026-11-05" }
            ]
            """);

        ExperimentConditions result = resolver.Resolve(1, new ItemId("letter/zaner-bloser/t"), new DateOnly(2026, 11, 10));

        Assert.Equal(["H2b.doubleOnlyAfterL1", "H5.instantCueOn"], result.Ids);
        Assert.Equal(2, result.Overrides.Count);
        // другому профилю достаётся только условие для «*»
        Assert.Equal(["H2b.doubleOnlyAfterL1"], resolver.Resolve(2, new ItemId("letter/zaner-bloser/t"), new DateOnly(2026, 11, 10)).Ids);
    }

    [Theory]
    [InlineData("[{ \"id\": \"A\" }, { \"id\": \"A\" }]", "[]", "duplicate condition id")]
    [InlineData("[{ \"overrides\": {} }]", "[]", "'id'")]
    [InlineData("[{ \"id\": \"A\", \"overrides\": { \"k\": null } }]", "[]", "overrides.k")]
    [InlineData("[{ \"id\": \"A\", \"extra\": 1 }]", "[]", "unknown or malformed field")]
    [InlineData("[{ \"id\": \"A\" }]", "[{ \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"B\", \"from\": \"2026-11-02\" }]", "unknown condition 'B'")]
    [InlineData("[{ \"id\": \"A\" }]", "[{ \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"A\", \"from\": \"02.11.2026\" }]", "yyyy-MM-dd")]
    [InlineData("[{ \"id\": \"A\" }]", "[{ \"profile\": \"all\", \"items\": [\"x\"], \"condition\": \"A\", \"from\": \"2026-11-02\" }]", "profile")]
    [InlineData("[{ \"id\": \"A\" }]", "[{ \"profile\": 1, \"items\": [], \"condition\": \"A\", \"from\": \"2026-11-02\" }]", "at least one item")]
    [InlineData("[{ \"id\": \"A\" }]", "[{ \"profile\": 1, \"condition\": \"A\", \"from\": \"2026-11-02\" }]", "are required")]
    [InlineData("{}", "[]", "expected an array")]
    public void Malformed_descriptions_are_rejected(string conditions, string assignments, string expectedMessage)
    {
        ConfigException ex = Assert.Throws<ConfigException>(() => ExperimentResolver.Parse(conditions, assignments));

        Assert.Contains(ex.Issues, i => i.Contains(expectedMessage, StringComparison.Ordinal));
    }

    [Fact]
    public void Assignments_that_can_apply_together_and_set_a_key_differently_are_rejected()
    {
        ConfigException ex = Assert.Throws<ConfigException>(() => ExperimentResolver.Parse(
            Conditions,
            """
            [
              { "profile": "*", "items": ["letter/zaner-bloser/o"], "condition": "H5.instantCueOn",  "from": "2026-11-02" },
              { "profile": 1,   "items": ["letter/zaner-bloser/o"], "condition": "H5.instantCueOff", "from": "2026-11-09" }
            ]
            """));
        Assert.Contains(ex.Issues, i => i.Contains("feedback.instantCues", StringComparison.Ordinal));

        // Разные профили или разные элементы — не пересекаются, ошибки нет.
        _ = ExperimentResolver.Parse(
            Conditions,
            """
            [
              { "profile": 1, "items": ["letter/zaner-bloser/o"], "condition": "H5.instantCueOn",  "from": "2026-11-02" },
              { "profile": 2, "items": ["letter/zaner-bloser/o"], "condition": "H5.instantCueOff", "from": "2026-11-02" },
              { "profile": 1, "items": ["letter/zaner-bloser/a"], "condition": "H5.instantCueOff", "from": "2026-11-02" }
            ]
            """);
    }
}
