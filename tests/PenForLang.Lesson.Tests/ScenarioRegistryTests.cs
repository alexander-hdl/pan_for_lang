using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Tests;

public class ScenarioRegistryTests
{
    private sealed class StubScenario(string code, params ItemKind[] targets) : IExerciseScenario
    {
        public string Code => code;

        public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind>(targets);

        public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    [Fact]
    public void Get_returns_the_registered_scenario_and_lists_codes_in_order()
    {
        var e04 = new StubScenario("E04", ItemKind.Letter);
        var registry = new ScenarioRegistry([e04, new StubScenario("E01", ItemKind.Letter)]);

        Assert.Same(e04, registry.Get("E04"));
        Assert.Equal(["E01", "E04"], registry.Codes);
        Assert.True(registry.TryGet("E01", out _));
    }

    [Fact]
    public void Unknown_code_is_rejected()
    {
        var registry = new ScenarioRegistry([new StubScenario("E01", ItemKind.Letter)]);

        ScenarioRegistryException ex = Assert.Throws<ScenarioRegistryException>(() => registry.Get("E99"));
        Assert.Contains("E99", ex.Message, StringComparison.Ordinal);
        Assert.False(registry.TryGet("E99", out _));
    }

    [Fact]
    public void Duplicate_code_is_rejected_with_both_type_names()
    {
        ScenarioRegistryException ex = Assert.Throws<ScenarioRegistryException>(
            () => new ScenarioRegistry([new StubScenario("E04"), new StubScenario("E04")]));

        Assert.Contains("E04", ex.Message, StringComparison.Ordinal);
        Assert.Contains("twice", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Empty_code_is_rejected(string code)
    {
        Assert.Throws<ScenarioRegistryException>(() => new ScenarioRegistry([new StubScenario(code)]));
    }

    [Fact]
    public void Resolve_checks_that_the_target_kind_is_supported()
    {
        var registry = new ScenarioRegistry([new StubScenario("E04", ItemKind.Letter)]);

        Assert.NotNull(registry.Resolve(ScenarioTestSupport.Task("E04", new ItemRef(ItemKind.Letter, "a", null))));
        Assert.Throws<ScenarioRegistryException>(
            () => registry.Resolve(ScenarioTestSupport.Task("E04", new ItemRef(ItemKind.Word, "cat", null))));
        Assert.Throws<ScenarioRegistryException>(
            () => registry.Resolve(ScenarioTestSupport.Task("E05", new ItemRef(ItemKind.Letter, "a", null))));
    }

    [Fact]
    public void MissingFrom_reports_catalog_codes_without_a_scenario()
    {
        var registry = new ScenarioRegistry([new StubScenario("E01"), new StubScenario("E04")]);

        Assert.Equal(["E02", "E14a"], registry.MissingFrom(["E14a", "E01", "E02", "E04"]));
    }
}
