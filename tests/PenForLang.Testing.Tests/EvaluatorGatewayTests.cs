using System.Collections.Immutable;
using PenForLang.Application.Lesson;
using PenForLang.Core;
using PenForLang.Evaluation;
using PenForLang.Evaluation.Config;
using PenForLang.Glyphs;
using PenForLang.Glyphs.Loading;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Testing.Evaluation;
using PenForLang.Testing.Exercises;
using PenForLang.Testing.SynthInk;

namespace PenForLang.Testing.Tests;

/// <summary>Шлюз оценки (настоящий оценщик за портом), каталог ошибок и синтетическое перо.</summary>
public class EvaluatorGatewayTests
{
    private static readonly StyleId Zb = new("zaner-bloser");
    private static readonly InMemoryContentSource Content = LoadContent();
    private static readonly StylePack Pack = StyleLoader.LoadOrThrow(Content, "styles/zaner-bloser");
    private static readonly ErrorCatalog Catalog = ErrorCatalog.Parse(System.Text.Encoding.UTF8.GetString(ReadFile("config/errors.json")));

    private static readonly EvaluatorGateway Gateway = NewGateway();

    [Fact]
    public void Catalog_resolves_stop_by_mode_and_by_context()
    {
        Assert.True(Catalog.IsStop("L1", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.Isolated));
        Assert.False(Catalog.IsStop("L2", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.Isolated));
        Assert.True(Catalog.IsStop("L2", AttemptEvaluationMode.Dictation, PenForLang.Learner.LetterContext.Isolated));
        Assert.True(Catalog.IsStop("P1", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.WordFirst));
        Assert.False(Catalog.IsStop("P1", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.WordInner));
        Assert.True(Catalog.IsStop("P2", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.WordInner));
        Assert.False(Catalog.IsStop("P4", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.Isolated));   // strokeExtraAtLeast:2 — не стоп
        Assert.False(Catalog.IsStop("J1", AttemptEvaluationMode.Dictation, PenForLang.Learner.LetterContext.WordInner));

        ErrorFinding p1 = Catalog.ToErrorFinding("P1", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.Isolated);
        Assert.Equal(new ErrorFinding("P1", FindingAxis.Execution, true, true), p1);
        Assert.Equal(FindingAxis.Selection, Catalog.ToErrorFinding("L3", AttemptEvaluationMode.Dictation, PenForLang.Learner.LetterContext.Isolated).Axis);
        Assert.Equal("fb.start", Catalog.ToEvaluatedFinding("P1", AttemptEvaluationMode.Copy, PenForLang.Learner.LetterContext.Isolated).PhraseKey);

        // Код вне каталога (F1) — не стоп, приоритет 20, ось исполнения.
        EvaluatedFinding f1 = Catalog.ToEvaluatedFinding("F1", AttemptEvaluationMode.Dictation, PenForLang.Learner.LetterContext.Isolated);
        Assert.False(f1.IsStop);
        Assert.Equal(20, f1.Priority);
        Assert.Equal(FindingAxis.Execution, f1.Axis);
    }

    [Fact]
    public async Task Synthetic_pen_returns_ink_that_projects_back_to_the_generated_ruler_ink_deterministically()
    {
        var generatorHost = new SyntheticPenHost(Pack);
        var other = new SyntheticPenHost(Pack);
        InkCaptureSpec spec = Capture(new ItemRef(ItemKind.Letter, "a", Zb));

        InkAttempt a = await generatorHost.CaptureInkAsync(spec, TestContext.Current.CancellationToken);
        InkAttempt b = await other.CaptureInkAsync(spec, TestContext.Current.CancellationToken);

        Assert.Equal(InkCompletion.DoneButton, a.Completion);
        Assert.NotEmpty(a.Strokes);
        RulerInk ra = RulerProjection.Project(a);
        RulerInk rb = RulerProjection.Project(b);
        Assert.Equal(ra.Strokes.Length, rb.Strokes.Length);
        Assert.All(ra.Strokes.Zip(rb.Strokes), p => Assert.True(p.First.Points.SequenceEqual(p.Second.Points)));
        Assert.Equal(1, generatorHost.InkCalls);

        // Второй вызов — другое зерно: другой образец.
        InkAttempt c = await generatorHost.CaptureInkAsync(spec, TestContext.Current.CancellationToken);
        Assert.False(RulerProjection.Project(c).Strokes[0].Points.SequenceEqual(ra.Strokes[0].Points));

        generatorHost.GiveUp = true;
        Assert.Equal(InkCompletion.GiveUp, (await generatorHost.CaptureInkAsync(spec, TestContext.Current.CancellationToken)).Completion);
    }

    [Theory]
    [InlineData(ItemKind.Letter, "a", AttemptEvaluationMode.Copy)]
    [InlineData(ItemKind.Letter, "i", AttemptEvaluationMode.Dictation)]
    [InlineData(ItemKind.Word, "tin", AttemptEvaluationMode.Dictation)]
    public async Task Clean_synthetic_writing_is_evaluated_as_a_correct_attempt(ItemKind kind, string value, AttemptEvaluationMode mode)
    {
        var host = new SyntheticPenHost(Pack);
        TaskSpec task = Task(kind == ItemKind.Word ? "E16" : "E04", new ItemRef(kind, value, Zb));
        InkAttempt ink = await host.CaptureInkAsync(Capture(task.Target), TestContext.Current.CancellationToken);

        EvaluatedAttempt? result = await Gateway.EvaluateAsync(task, ink, mode, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.True(result.Input.Recognized);
        Assert.Equal(task.Target.ToItemId(), result.Input.Target.Item);
        Assert.Equal(FormBand.Learning, result.Input.Target.FormBand);
        Assert.InRange(result.Input.Target.Form!.Value, 0.5, 1.0);
        Assert.Equal(StopErrorKind.None, result.Extras.Stop);
        Assert.Equal(result.Input.Target.Form, result.Extras.Form);
        Assert.NotNull(result.Input.LatencyMs);
        Assert.True(result.Input.DurationMs > 0);
        if (kind == ItemKind.Word)
        {
            Assert.Equal(CardKind.WriteWord, result.Input.Card);
            Assert.Equal(["letter/zaner-bloser/t", "letter/zaner-bloser/i", "letter/zaner-bloser/n"],
                result.Input.Components.Where(c => c.Item.ToString().StartsWith("letter/", StringComparison.Ordinal)).Select(c => c.Item.ToString()));
            ElementEvaluation middle = result.Input.Components[1];
            Assert.Equal(PenForLang.Learner.LetterContext.WordInner, middle.LetterContext);
            Assert.Equal("t", middle.PreviousLetter);
            Assert.Equal("n", middle.NextLetter);
            Assert.Contains(result.Input.Components, c => c.Item.ToString().StartsWith("join/zaner-bloser/", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task E39_clean_word_has_full_grapheme_share_and_the_meaning_card()
    {
        var host = new SyntheticPenHost(Pack);
        TaskSpec task = Task("E39", new ItemRef(ItemKind.Word, "tin", Zb));
        InkAttempt ink = await host.CaptureInkAsync(Capture(task.Target), TestContext.Current.CancellationToken);

        EvaluatedAttempt? result = await Gateway.EvaluateAsync(task, ink, AttemptEvaluationMode.Dictation, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(CardKind.RecallMeaningWord, result.Input.Card);
        Assert.Equal(1.0, result.Input.CorrectGraphemeShare);
    }

    [Fact]
    public async Task A_mutated_start_gives_a_process_stop_error_with_a_catalog_phrase()
    {
        var generator = new SynthInkGenerator(Pack.Manifest);
        RulerInk bad = generator.Mutate(Pack.GetGlyph("a"), SynthMutation.WrongStart, 1)!.Ink;
        InkAttempt good = await new SyntheticPenHost(Pack).CaptureInkAsync(Capture(new ItemRef(ItemKind.Letter, "a", Zb)), TestContext.Current.CancellationToken);
        InkAttempt ink = good with
        {
            Strokes = [.. bad.Strokes.Select(s => new InkStroke(s.Index, [.. s.Points.Select(p => Sample(p))]))],
        };

        EvaluatedAttempt? result = await Gateway.EvaluateAsync(Task("E04", new ItemRef(ItemKind.Letter, "a", Zb)), ink, AttemptEvaluationMode.Copy, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Contains(result.Findings, f => f is { Code: "P1", IsStop: true, IsProcess: true, PhraseKey: "fb.start" });
        Assert.Equal(StopErrorKind.Process, result.Extras.Stop);
        Assert.Contains(result.Input.Target.Findings, f => f is { Code: "P1", IsStop: true });
    }

    [Fact]
    public async Task Empty_ink_is_not_recognized_and_a_phrase_is_not_evaluated()
    {
        EvaluatedAttempt? empty = await Gateway.EvaluateAsync(
            Task("E04", new ItemRef(ItemKind.Letter, "a", Zb)), ScriptedExerciseHost.Ink(), AttemptEvaluationMode.Copy, TestContext.Current.CancellationToken);
        Assert.Null(empty);

        EvaluatedAttempt? phrase = await Gateway.EvaluateAsync(
            Task("E21", new ItemRef(ItemKind.Phrase, "p1", Zb)), ScriptedExerciseHost.Ink(), AttemptEvaluationMode.Dictation, TestContext.Current.CancellationToken);
        Assert.NotNull(phrase);
        Assert.True(phrase.Input.Recognized);
        Assert.Equal(CardKind.WritePhrase, phrase.Input.Card);
        Assert.Empty(phrase.Findings);
        Assert.Equal(PenForLang.Core.Confidence.High, phrase.Input.Confidence);
        Assert.Null(phrase.Input.Target.Form);
    }

    private static PenSample Sample(RulerPoint p)
    {
        var frame = new GuideFrame(40, 240, 32, 4, 3, null, Zb);
        (double x, double y) = RulerProjection.ToSurface(frame, p.U, p.V);
        return new PenSample(p.TimeUs, x, y, p.Pressure, 0, 0, PenPhase.Move, PenButtons.None, SampleFlags.None, 1);
    }

    private static InkCaptureSpec Capture(ItemRef target) =>
        new(target, ScaffoldSpec.Guides, CompletionPolicy.ForSequence(TimeSpan.FromSeconds(10)), false, false);

    private static TaskSpec Task(string code, ItemRef target) => new()
    {
        Id = new TaskId(1),
        ExerciseCode = code,
        Target = target,
        Level = SupportLevel.L4,
        Scenario = ScenarioMode.Adaptive,
        FeedbackPolicy = FeedbackPolicyKind.ByStatus,
        Handedness = Handedness.Right,
        Seed = 1,
        Origin = TaskOrigin.Plan,
    };

    private static EvaluatorGateway NewGateway()
    {
        ScoringConfig scoring = ScoringConfigLoader.Load(Content);
        return new EvaluatorGateway(Pack, new LetterEvaluator(scoring), new WordEvaluator(scoring), Catalog);
    }

    private static byte[] ReadFile(string relative) => File.ReadAllBytes(Path.Combine(FindRoot(), "content", relative));

    private static InMemoryContentSource LoadContent()
    {
        string content = Path.Combine(FindRoot(), "content");
        var source = new InMemoryContentSource();
        foreach (string file in Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories))
        {
            source.Add(Path.GetRelativePath(content, file).Replace('\\', '/'), File.ReadAllBytes(file));
        }

        return source;
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PenForLang.sln not found above " + AppContext.BaseDirectory);
    }
}
