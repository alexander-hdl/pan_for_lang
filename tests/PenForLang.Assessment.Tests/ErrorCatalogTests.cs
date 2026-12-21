using System.Text.Json;
using PenForLang.Application.Lesson;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Assessment.Tests;

/// <summary>Чистая функция <see cref="ErrorCatalog.Parse"/>: стоповость, значения по умолчанию, допуски формата JSON.</summary>
public class ErrorCatalogTests
{
    // Комментарий и висячие запятые — нарочно.
    private const string Json = """
        {
          // каталог
          "codes": [
            { "code": "A1", "priority": 1, "axis": "selection", "stop": true, },
            { "code": "M1", "priority": 2, "axis": "execution", "process": true, "phrase": "fb.m", "stop": { "dictation": true, "copy": false } },
            { "code": "C1", "priority": 3, "axis": "execution", "stop": { "isolated": false, "wordFirst": true, "wordInner": false } },
            { "code": "S1", "priority": 4, "axis": "execution", "stop": "strokeExtraAtLeast:2" },
          ],
        }
        """;

    private static readonly ErrorCatalog Catalog = ErrorCatalog.Parse(Json);

    [Fact]
    public void Parse_tolerates_comments_and_trailing_commas()
    {
        Assert.Equal(4, Catalog.Entries.Count);
        Assert.Equal("fb.m", Catalog.Find("M1")!.Phrase);
        Assert.True(Catalog.Find("M1")!.IsProcess);
    }

    [Fact]
    public void Stop_by_mode()
    {
        Assert.True(Catalog.IsStop("M1", AttemptEvaluationMode.Dictation, LetterContext.Isolated));
        Assert.False(Catalog.IsStop("M1", AttemptEvaluationMode.Copy, LetterContext.Isolated));
        Assert.False(Catalog.IsStop("M1", AttemptEvaluationMode.Trace, LetterContext.Isolated));
        Assert.True(Catalog.IsStop("A1", AttemptEvaluationMode.Copy, LetterContext.WordInner));
    }

    [Fact]
    public void Stop_by_context()
    {
        Assert.False(Catalog.IsStop("C1", AttemptEvaluationMode.Copy, LetterContext.Isolated));
        Assert.True(Catalog.IsStop("C1", AttemptEvaluationMode.Copy, LetterContext.WordFirst));
        Assert.False(Catalog.IsStop("C1", AttemptEvaluationMode.Copy, LetterContext.WordInner));
    }

    [Fact]
    public void Stroke_extra_rule_string_is_not_stop()
    {
        Assert.False(Catalog.IsStop("S1", AttemptEvaluationMode.Dictation, LetterContext.WordFirst));
        Assert.Null(Catalog.Find("S1")!.StopAlways);
    }

    [Fact]
    public void Unknown_code_is_not_stop_with_default_priority()
    {
        Assert.False(Catalog.IsStop("ZZ", AttemptEvaluationMode.Dictation, LetterContext.Isolated));
        Assert.Equal(20, Catalog.PriorityOf("ZZ"));
        Assert.Equal(FindingAxis.Execution, Catalog.ToEvaluatedFinding("ZZ", AttemptEvaluationMode.Dictation, LetterContext.Isolated).Axis);
    }

    [Fact]
    public void Parse_without_codes_throws()
    {
        Assert.Throws<JsonException>(() => ErrorCatalog.Parse("{}"));
    }
}
