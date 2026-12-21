using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Exercises.Scenarios;
using PenForLang.Lesson.Feedback;
using PenForLang.Testing;
using PenForLang.Testing.Exercises;

namespace PenForLang.Lesson.Tests;

/// <summary>Сценарии блока 1 (E02, E03, E07, E14, E15, E16, E21, E37, E39) на фейк-хосте.</summary>
public class ScenarioBlock1Tests
{
    private const string Params = """
        {
          "schema": "pfl.exercises.params/1",
          "E02": { "attempts": { "min": 1, "max": 2 } },
          "E03": { "attempts": { "min": 2, "max": 3 } },
          "E04": { "flashMs": 2000, "attempts": { "min": 2, "max": 3 } },
          "E07": { "attempts": { "min": 1, "max": 1 } },
          "E14": { "optionCount": 3, "requeueMin": 2, "requeueMax": 4 },
          "E15": { "attempts": { "min": 1, "max": 1 } },
          "E16": { "requeueMin": 2, "requeueMax": 4 },
          "E21": { "attempts": { "min": 1, "max": 1 }, "lines": 2 },
          "E37": { "audioRepeats": 2, "copyAttempts": 1 },
          "E39": { "firstLetters": 0, "requeueMin": 2, "requeueMax": 4 }
        }
        """;

    private static readonly StyleId Style = new("zaner-bloser");
    private static readonly ItemRef LetterA = new(ItemKind.Letter, "a", Style);
    private static readonly ItemRef WordCat = new(ItemKind.Word, "cat", Style);
    private static readonly ItemRef PhraseP = new(ItemKind.Phrase, "a cat", Style);

    private static ExerciseSteps Steps() => new(new FakeClock(), new ImmediateExerciseDelay());

    private static TaskSpec Task(string code, ItemRef target, TaskOrigin origin = TaskOrigin.Plan) =>
        ScenarioTestSupport.Task(code, target) with { Origin = origin };

    private static ScriptedEvaluationSeam Seam(params AttemptOutcome[] outcomes) =>
        new(outcomes.Select(o => ScenarioTestSupport.Assessment(o)));

    // ---------- E02 ----------

    [Fact]
    public async Task E02_animates_then_shows_the_model_under_the_pen_and_writes_once_when_the_first_attempt_is_clean()
    {
        var evaluation = Seam(AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            Assert.IsType<AnimateModel>(p.Stimulus);
            Assert.True(p.Scaffold.Kinds.HasFlag(ScaffoldKind.StartDot | ScaffoldKind.Arrows | ScaffoldKind.ModelUnderPen));
        });
        host.ExpectPresent(p => Assert.Equal(ModelPosition.UnderPen, Assert.IsType<ShowModel>(p.Stimulus).Position));
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec =>
        {
            Assert.Equal(CompletionKind.Letter, spec.Completion.Kind);
            Assert.True(spec.Scaffold.Kinds.HasFlag(ScaffoldKind.ModelUnderPen | ScaffoldKind.StartDot));
        });

        ExerciseResult result = await new TraceScenario(Steps()).RunAsync(
            Task("E02", LetterA), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Single(result.Attempts);
        Assert.Equal([AttemptEvaluationMode.Trace], evaluation.Modes);
        Assert.Equal(ExerciseEndReason.Completed, result.End);
    }

    [Fact]
    public async Task E02_gives_a_second_attempt_after_an_error()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink()).ExpectInk(ScriptedExerciseHost.Ink());

        ExerciseResult result = await new TraceScenario(Steps()).RunAsync(
            Task("E02", LetterA), ScenarioTestSupport.Context(Seam(AttemptOutcome.Wrong, AttemptOutcome.Correct), Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal([1, 2], result.Attempts.Select(a => a.AttemptNo));
    }

    // ---------- E03 ----------

    [Fact]
    public async Task E03_shows_the_model_above_the_line_and_writes_twice_in_copy_mode()
    {
        var evaluation = Seam(AttemptOutcome.Correct, AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            Assert.Equal(ModelPosition.AboveLine, Assert.IsType<ShowModel>(p.Stimulus).Position);
            Assert.True(p.Scaffold.Kinds.HasFlag(ScaffoldKind.Guides | ScaffoldKind.ModelAbove));
        });
        host.ExpectInk(ScriptedExerciseHost.Ink()).ExpectInk(ScriptedExerciseHost.Ink());

        ExerciseResult result = await new CopyScenario(Steps()).RunAsync(
            Task("E03", WordCat), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal(2, result.Attempts.Count);
        Assert.All(evaluation.Modes, m => Assert.Equal(AttemptEvaluationMode.Copy, m));
    }

    [Fact]
    public async Task E03_cancelled_attempt_interrupts_the_exercise()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink(InkCompletion.Cancelled));

        ExerciseResult result = await new CopyScenario(Steps()).RunAsync(
            Task("E03", LetterA), ScenarioTestSupport.Context(paramsJson: Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal(ExerciseEndReason.Interrupted, result.End);
    }

    // ---------- E07 ----------

    [Fact]
    public async Task E07_plays_the_letter_sound_then_dictation()
    {
        var evaluation = Seam(AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            PlayAudio audio = Assert.IsType<PlayAudio>(p.Stimulus);
            Assert.Equal([ExerciseAudioKeys.LetterPhoneme("a")], audio.Keys);
            Assert.Equal(ScaffoldSpec.Guides, p.Scaffold);
        });
        host.ExpectInk(ScriptedExerciseHost.Ink());

        ExerciseResult result = await new SoundToLetterScenario(Steps()).RunAsync(
            Task("E07", LetterA), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal([AttemptEvaluationMode.Dictation], evaluation.Modes);
        Assert.Empty(result.FollowUps);
    }

    [Fact]
    public async Task E07_asks_for_one_immediate_retry_when_nothing_was_recognized_but_not_from_the_retry_itself()
    {
        foreach ((TaskOrigin origin, int expected) in new[] { (TaskOrigin.Plan, 1), (TaskOrigin.RetryU0, 0) })
        {
            var host = new ScriptedExerciseHost();
            host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());

            ExerciseResult result = await new SoundToLetterScenario(Steps()).RunAsync(
                Task("E07", LetterA, origin), ScenarioTestSupport.Context(ScenarioTestSupport.NoAssessments(1), Params), host, CancellationToken.None);

            Assert.Equal(expected, result.FollowUps.OfType<RetryNowOnce>().Count());
        }
    }

    // ---------- E37 ----------

    [Fact]
    public async Task E37_runs_audio_twice_then_image_then_printed_with_animation_then_continue_then_copy()
    {
        var evaluation = Seam(AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        for (int i = 0; i < 2; i++)
        {
            host.ExpectPresent(p =>
            {
                PlayAudio audio = Assert.IsType<PlayAudio>(p.Stimulus);
                Assert.Equal(VoicePolicy.Fixed, audio.Voice);
                Assert.Equal([ExerciseAudioKeys.Word("cat")], audio.Keys);
            });
        }

        host.ExpectPresent(p =>
        {
            StimulusSet set = Assert.IsType<StimulusSet>(p.Stimulus);
            ShowImage image = Assert.IsType<ShowImage>(set.Parts[0]);
            Assert.Equal(ImageTiming.AsPrompt, image.When);
            Assert.True(image.ShowTranslation);
            Assert.IsType<PlayAudio>(set.Parts[1]);
        });
        host.ExpectPresent(p =>
        {
            StimulusSet set = Assert.IsType<StimulusSet>(p.Stimulus);
            Assert.True(Assert.IsType<ShowPrinted>(set.Parts[0]).VisibleWhileWriting);
            Assert.IsType<AnimateModel>(set.Parts[1]);
        });
        host.ExpectWaitContinue();
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec => Assert.Equal(CompletionKind.Word, spec.Completion.Kind));

        ExerciseResult result = await new FirstEncounterWordScenario(Steps()).RunAsync(
            Task("E37", WordCat), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Single(result.Attempts);
        Assert.Equal([AttemptEvaluationMode.Copy], evaluation.Modes);
    }

    // ---------- E15 ----------

    [Fact]
    public async Task E15_keeps_the_printed_word_visible_and_copies_once()
    {
        var evaluation = Seam(AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p => Assert.True(Assert.IsType<ShowPrinted>(p.Stimulus).VisibleWhileWriting));
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec => Assert.True(spec.Scaffold.Kinds.HasFlag(ScaffoldKind.Guides)));

        ExerciseResult result = await new ReadWriteScenario(Steps()).RunAsync(
            Task("E15", WordCat), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Single(result.Attempts);
        Assert.Equal([AttemptEvaluationMode.Copy], evaluation.Modes);
    }

    // ---------- E16 ----------

    [Fact]
    public async Task E16_plays_rotating_audio_with_replay_and_writes_in_dictation_mode()
    {
        var evaluation = Seam(AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            PlayAudio audio = Assert.IsType<PlayAudio>(p.Stimulus);
            Assert.Equal(VoicePolicy.Rotate, audio.Voice);
            Assert.True(audio.ReplayButton);
        });
        host.ExpectInk(ScriptedExerciseHost.Ink());

        ExerciseResult result = await new DictationScenario(Steps()).RunAsync(
            Task("E16", WordCat) with { FeedbackPolicy = FeedbackPolicyKind.StopOnly },
            ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal([AttemptEvaluationMode.Dictation], evaluation.Modes);
        Assert.Empty(result.FollowUps);
    }

    [Fact]
    public async Task E16_an_empty_assessment_asks_for_exactly_one_retry()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());

        ExerciseResult result = await new DictationScenario(Steps()).RunAsync(
            Task("E16", WordCat), ScenarioTestSupport.Context(ScenarioTestSupport.NoAssessments(1), Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.IsType<RetryNowOnce>(Assert.Single(result.FollowUps));
    }

    [Fact]
    public async Task E16_a_wrong_attempt_is_requeued_with_the_range_from_params()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());

        ExerciseResult result = await new DictationScenario(Steps()).RunAsync(
            Task("E16", WordCat), ScenarioTestSupport.Context(Seam(AttemptOutcome.Wrong), Params), host, CancellationToken.None);

        Assert.Equal(new Requeue(2, 4), Assert.Single(result.FollowUps));
    }

    // ---------- E39 ----------

    [Fact]
    public async Task E39_shows_image_with_translation_and_allows_give_up_without_a_timer()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            StimulusSet set = Assert.IsType<StimulusSet>(p.Stimulus);
            ShowImage image = Assert.IsType<ShowImage>(Assert.Single(set.Parts));   // FirstLetters = 0 в params: букв нет
            Assert.True(image.ShowTranslation);
        });
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec =>
        {
            Assert.True(spec.Completion.AllowGiveUp);
            Assert.Null(spec.Completion.Timer);
        });

        ExerciseResult result = await new PictureToWordScenario(Steps()).RunAsync(
            Task("E39", WordCat), ScenarioTestSupport.Context(Seam(AttemptOutcome.Correct), Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Empty(result.FollowUps);
    }

    [Fact]
    public async Task E39_first_letters_from_params_add_a_printed_hint_to_the_stimulus()
    {
        string json = Params.Replace("\"firstLetters\": 0", "\"firstLetters\": 1", StringComparison.Ordinal);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            StimulusSet set = Assert.IsType<StimulusSet>(p.Stimulus);
            Assert.Equal(1, Assert.IsType<ShowPrinted>(set.Parts[1]).FirstLetters);
        });
        host.ExpectInk(ScriptedExerciseHost.Ink());

        await new PictureToWordScenario(Steps()).RunAsync(
            Task("E39", WordCat), ScenarioTestSupport.Context(Seam(AttemptOutcome.Correct), json), host, CancellationToken.None);

        host.AssertCompleted();
    }

    [Fact]
    public async Task E39_give_up_reveals_the_answer_and_requeues()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink(InkCompletion.GiveUp));
        host.ExpectFeedback(plan =>
        {
            Assert.Equal(FeedbackPolicyKind.RevealAnswer, plan.Policy);
            Assert.True(plan.Reveal!.ShowWord);
            Assert.True(plan.Reveal.PlaySound);
        });

        ExerciseResult result = await new PictureToWordScenario(Steps()).RunAsync(
            Task("E39", WordCat), ScenarioTestSupport.Context(paramsJson: Params), host, CancellationToken.None);

        host.AssertCompleted();
        AttemptRecord attempt = Assert.Single(result.Attempts);
        Assert.Equal(InkCompletion.GiveUp, attempt.Completion);
        Assert.Equal(FeedbackPolicyKind.RevealAnswer, attempt.Feedback!.Policy);
        Assert.Equal(new Requeue(2, 4), Assert.Single(result.FollowUps));
    }

    [Fact]
    public async Task E39_wrong_attempt_reveals_the_answer_and_requeues()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink()).ExpectFeedback();

        ExerciseResult result = await new PictureToWordScenario(Steps()).RunAsync(
            Task("E39", WordCat), ScenarioTestSupport.Context(Seam(AttemptOutcome.Wrong), Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal(new Requeue(2, 4), Assert.Single(result.FollowUps));
        Assert.Equal(FeedbackPolicyKind.RevealAnswer, result.Attempts[0].Feedback!.Policy);
    }

    // ---------- E14 ----------

    private static CurriculumView Curriculum() => new()
    {
        DistractorsByWord = new Dictionary<string, WordChoiceSet>
        {
            ["cat"] = new("кошка", ["собака", "дом", "лишний"]),
        },
    };

    [Fact]
    public async Task E14_builds_three_text_options_and_records_a_correct_choice_without_followups()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p => Assert.IsType<ShowPrinted>(p.Stimulus));
        host.ExpectChoice(new ChoiceResponse(0, 900), spec =>
        {
            Assert.Equal(3, spec.Options.Length);
            Assert.All(spec.Options, o => Assert.Equal(ChoiceOptionKind.Text, o.Kind));
            Assert.Equal("кошка", spec.Options[spec.CorrectIndex].Value);
            Assert.Equal(["кошка", "собака", "дом"], spec.Options.Select(o => o.Value));
        });
        host.ExpectPresent(p =>
        {
            StimulusSet set = Assert.IsType<StimulusSet>(p.Stimulus);
            Assert.Equal(ImageTiming.AfterAnswer, Assert.IsType<ShowImage>(set.Parts[0]).When);
            Assert.IsType<PlayAudio>(set.Parts[1]);
        });

        ExerciseResult result = await new ReadWordScenario(Steps()).RunAsync(
            Task("E14", WordCat), ScenarioTestSupport.Context(paramsJson: Params, curriculum: Curriculum()), host, CancellationToken.None);

        host.AssertCompleted();
        AttemptRecord attempt = Assert.Single(result.Attempts);
        Assert.Equal(0, attempt.ChosenIndex);
        Assert.True(attempt.ChoiceCorrect);
        Assert.Equal(900, attempt.ChoiceLatencyMs);
        Assert.Empty(result.FollowUps);
    }

    [Fact]
    public async Task E14_wrong_choice_is_requeued()
    {
        var host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectChoice(new ChoiceResponse(2, 1500)).ExpectPresent();

        ExerciseResult result = await new ReadWordScenario(Steps()).RunAsync(
            Task("E14", WordCat), ScenarioTestSupport.Context(paramsJson: Params, curriculum: Curriculum()), host, CancellationToken.None);

        Assert.False(result.Attempts[0].ChoiceCorrect);
        Assert.Equal(new Requeue(2, 4), Assert.Single(result.FollowUps));
    }

    [Fact]
    public async Task E14_without_options_in_the_curriculum_view_fails_loudly()
    {
        var host = new ScriptedExerciseHost();
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ReadWordScenario(Steps()).RunAsync(
            Task("E14", WordCat), ScenarioTestSupport.Context(paramsJson: Params), host, CancellationToken.None));
    }

    // ---------- E21 ----------

    [Fact]
    public async Task E21_shows_the_phrase_on_two_lines_and_copies_multiline()
    {
        var evaluation = Seam(AttemptOutcome.Correct);
        var host = new ScriptedExerciseHost();
        host.ExpectPresent(p =>
        {
            Assert.True(Assert.IsType<ShowPrinted>(p.Stimulus).VisibleWhileWriting);
            Assert.Equal(2, p.Scaffold.Lines);
        });
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec =>
        {
            Assert.True(spec.Multiline);
            Assert.Equal(CompletionKind.Phrase, spec.Completion.Kind);
            Assert.Equal(2, spec.Scaffold.Lines);
        });

        ExerciseResult result = await new PhraseCopyScenario(Steps()).RunAsync(
            Task("E21", PhraseP), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Single(result.Attempts);
        Assert.Equal([AttemptEvaluationMode.Copy], evaluation.Modes);
    }

    // ---------- каталог ----------

    private static readonly (string Code, ItemRef Target)[] Resolvable =
    [
        ("E01", LetterA), ("E02", LetterA), ("E03", WordCat), ("E04", LetterA), ("E07", LetterA), ("E14", WordCat),
        ("E15", WordCat), ("E16", WordCat), ("E21", PhraseP), ("E37", WordCat), ("E39", WordCat),
    ];

    [Fact]
    public void Block1_catalog_registers_eleven_scenarios_without_duplicates_and_resolves_every_code()
    {
        var registry = new ScenarioRegistry(ScenarioCatalog.Block1(Steps()));

        Assert.Equal(["E01", "E02", "E03", "E04", "E07", "E14", "E15", "E16", "E21", "E37", "E39"], registry.Codes);
        foreach ((string code, ItemRef target) in Resolvable)
        {
            Assert.Equal(code, registry.Resolve(Task(code, target)).Code);
        }
    }

    [Fact]
    public void Block1_catalog_rejects_a_wrong_target_kind()
    {
        var registry = new ScenarioRegistry(ScenarioCatalog.Block1(Steps()));

        Assert.Throws<ScenarioRegistryException>(() => registry.Resolve(Task("E39", LetterA)));
    }

    [Fact]
    public void Real_params_json_loads_and_every_block1_type_parses()
    {
        string root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "content", "exercises", "params.json")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        Assert.NotNull(root);
        var source = new InMemoryContentSource().Add(
            ExerciseParamsLoader.DefaultPath, File.ReadAllText(Path.Combine(root, "content", "exercises", "params.json")));
        ExerciseParams p = ExerciseParamsLoader.Load(source, ScenarioTestSupport.Catalog);

        Assert.Equal(new AttemptRange(1, 2), p.For<TraceParams>("E02").Attempts);
        Assert.Equal(new AttemptRange(2, 3), p.For<CopyParams>("E03").Attempts);
        Assert.Equal(2000, p.For<MemoryParams>("E04").FlashMs);
        _ = p.For<SoundToLetterParams>("E07");
        _ = p.For<ReadWordParams>("E14");
        _ = p.For<ReadWriteParams>("E15");
        _ = p.For<DictationParams>("E16");
        _ = p.For<PhraseCopyParams>("E21");
        _ = p.For<FirstEncounterParams>("E37");
        _ = p.For<PictureToWordParams>("E39");
    }

    // ---------- таблица карточек ----------

    [Theory]
    [InlineData("E01", ItemKind.Letter, CardKind.WriteSoundCursive)]
    [InlineData("E02", ItemKind.Letter, CardKind.WriteSoundCursive)]
    [InlineData("E03", ItemKind.Letter, CardKind.WriteSoundCursive)]
    [InlineData("E04", ItemKind.Letter, CardKind.WriteSoundCursive)]
    [InlineData("E07", ItemKind.Letter, CardKind.WriteSoundCursive)]
    [InlineData("E03", ItemKind.Word, CardKind.WriteWord)]
    [InlineData("E15", ItemKind.Word, CardKind.WriteWord)]
    [InlineData("E16", ItemKind.Word, CardKind.WriteWord)]
    [InlineData("E37", ItemKind.Word, CardKind.WriteWord)]
    [InlineData("E39", ItemKind.Word, CardKind.RecallMeaningWord)]
    [InlineData("E14", ItemKind.Word, CardKind.ReadWord)]
    [InlineData("E21", ItemKind.Phrase, CardKind.WritePhrase)]
    public void Cards_table_maps_exercise_and_target_to_the_credited_card(string code, ItemKind target, CardKind expected) =>
        Assert.Equal(expected, ExerciseCards.CardOf(code, target));

    [Fact]
    public void Cards_table_has_no_card_for_an_unsupported_combination()
    {
        Assert.Null(ExerciseCards.CardOf("E39", ItemKind.Letter));
        Assert.Null(ExerciseCards.CardOf("E99", ItemKind.Word));
    }

    [Theory]
    [InlineData("E02", true)]
    [InlineData("E03", true)]
    [InlineData("E37", true)]
    [InlineData("E04", false)]
    [InlineData("E15", false)]
    [InlineData("E39", false)]
    public void Execution_only_flag_is_set_for_trace_copy_and_first_encounter(string code, bool expected) =>
        Assert.Equal(expected, ExerciseCards.ExecutionOnly(code));

    [Fact]
    public void Execution_only_agrees_with_the_single_source_in_Learner_for_every_known_code()
    {
        for (int n = 1; n <= 41; n++)
        {
            string code = $"E{n:00}";
            Assert.Equal(PenForLang.Learner.ExerciseCodes.IsCopyOnly(code), ExerciseCards.ExecutionOnly(code));
        }

        Assert.All(PenForLang.Learner.ExerciseCodes.CopyOnly, c => Assert.True(ExerciseCards.ExecutionOnly(c)));
    }

    [Theory]
    [InlineData("E02", AttemptEvaluationMode.Trace)]
    [InlineData("E03", AttemptEvaluationMode.Copy)]
    [InlineData("E04", AttemptEvaluationMode.Memory)]
    [InlineData("E07", AttemptEvaluationMode.Dictation)]
    [InlineData("E15", AttemptEvaluationMode.Copy)]
    [InlineData("E16", AttemptEvaluationMode.Dictation)]
    [InlineData("E21", AttemptEvaluationMode.Copy)]
    [InlineData("E37", AttemptEvaluationMode.Copy)]
    [InlineData("E39", AttemptEvaluationMode.Dictation)]
    public void Mode_table_matches_the_scenarios(string code, AttemptEvaluationMode expected) =>
        Assert.Equal(expected, ExerciseCards.ModeOf(code));

    [Fact]
    public void Mode_of_an_exercise_without_evaluated_writing_throws() =>
        Assert.Throws<ArgumentException>(() => ExerciseCards.ModeOf("E14"));
}
