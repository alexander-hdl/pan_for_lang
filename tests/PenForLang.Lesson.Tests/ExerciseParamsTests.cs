using PenForLang.Core;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Tests;

public class ExerciseParamsTests
{
    // Фрагмент ARCHITECTURE.md §5.4 (с комментарием — формат допускает).
    private const string Sample = """
        {
          "schema": "pfl.exercises.params/1",
          // фрагмент
          "E02": { "attempts": { "min": 1, "max": 2 } },
          "E04": { "flashMs": 2000, "attempts": { "min": 2, "max": 3 } },
          "E14a": { "x": 1 }
        }
        """;

    private static ExerciseParams Load(string json) =>
        ExerciseParamsLoader.Load(new InMemoryContentSource().Add(ExerciseParamsLoader.DefaultPath, json), ScenarioTestSupport.Catalog);

    [Fact]
    public void Loads_through_the_content_port_and_reads_typed_params()
    {
        ExerciseParams p = Load(Sample);

        MemoryParams e04 = p.For<MemoryParams>("E04");
        Assert.Equal(2000, e04.FlashMs);
        Assert.Equal(new AttemptRange(2, 3), e04.Attempts);
        Assert.Equal(["E02", "E04", "E14a"], p.Codes.Order(StringComparer.Ordinal));
        Assert.True(p.Has("E02"));
    }

    [Fact]
    public void Missing_exercise_is_an_error()
    {
        Assert.Throws<ExerciseParamsException>(() => Load(Sample).For<MemoryParams>("E16"));
    }

    [Fact]
    public void Params_that_do_not_match_the_type_are_an_error()
    {
        // E02 не содержит flashMs: для MemoryParams это не «ноль по умолчанию», а ошибка данных.
        Assert.Throws<ExerciseParamsException>(() => Load(Sample).For<MemoryParams>("E02"));
    }

    [Fact]
    public void File_missing_wrong_schema_bad_code_or_shape_is_rejected()
    {
        Assert.Throws<ExerciseParamsException>(() => ExerciseParamsLoader.Load(new InMemoryContentSource(), ScenarioTestSupport.Catalog));
        Assert.Throws<ExerciseParamsException>(() => Load("""{ "schema": "pfl.exercises.params/2" }"""));
        Assert.Throws<ExerciseParamsException>(() => Load("""{ "E04": {} }"""));
        Assert.Throws<ExerciseParamsException>(() => Load("""{ "schema": "pfl.exercises.params/1", "X04": {} }"""));
        Assert.Throws<ExerciseParamsException>(() => Load("""{ "schema": "pfl.exercises.params/1", "E99": {} }"""));   // похож на код, но не из каталога
        Assert.Throws<ExerciseParamsException>(() => Load("""{ "schema": "pfl.exercises.params/1", "E04": 5 }"""));
        Assert.Throws<ExerciseParamsException>(() => Load("[1,"));
    }

    [Theory]
    [InlineData("""{ "flashMs": 2000, "flashMS": 1, "attempts": { "min": 2, "max": 3 } }""")]       // лишний ключ (опечатка в регистре)
    [InlineData("""{ "flashMs": 2000, "attempts": { "min": 2, "max": 3, "maxx": 4 } }""")]         // опечатка во вложенном
    [InlineData("""{ "flashMs": 2000, "attempts": { "min": 3, "max": 2 } }""")]                    // Min > Max
    [InlineData("""{ "flashMs": 2000, "attempts": { "min": -1, "max": 2 } }""")]                   // Min < 0
    [InlineData("""{ "flashMs": 2000, "attempts": { "min": 2 } }""")]                              // нет обязательного max
    [InlineData("""{ "attempts": { "min": 2, "max": 3 } }""")]                                     // нет обязательного flashMs
    public void Violating_params_are_errors_not_silent_defaults(string e04)
    {
        ExerciseParams p = Load($$"""{ "schema": "pfl.exercises.params/1", "E04": {{e04}} }""");

        Assert.Throws<ExerciseParamsException>(() => p.For<MemoryParams>("E04"));
    }

    [Fact]
    public void Unregistered_params_type_is_a_programming_error()
    {
        Assert.Throws<InvalidOperationException>(() => Load(Sample).For<UnregisteredParams>("E02"));
    }

    private sealed record UnregisteredParams(int A);
}
