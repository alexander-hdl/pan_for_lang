using System.Text.Json;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Session;
using static PenForLang.Lesson.Tests.SessionTestSupport;

namespace PenForLang.Lesson.Tests;

public sealed class SessionPlannerTests
{
    private static readonly string[] Themes = ["t1", "t2"];

    private static SessionPlan Plan(PlanningInput input, SessionPlanConfig? config = null) => new SessionPlanner(config ?? Config()).Plan(input);

    private static string[] Codes(SessionPlan plan) => [.. plan.Tasks.Select(t => t.ExerciseCode)];

    private static IEnumerable<TaskSpec> Of(SessionPlan plan, string code) => plan.Tasks.Where(t => t.ExerciseCode == code);

    private static IReadOnlyList<PlanWord> Synthetic(int count, Func<int, string[]> themes) =>
        [.. Enumerable.Range(0, count).Select(i => new PlanWord($"w{i:00}", "ab" + new string('a', i), themes(i), "x"))];

    [Fact]
    public void Config_reads_real_values()
    {
        SessionPlanConfig c = Config();
        Assert.Equal(1, c.NewLettersPerSession);
        Assert.Equal(2, c.NewWordsPerSession);
        Assert.Equal(6, c.MaxSeparateReviewTasks);
        Assert.Equal(6, c.MaxOverdueMeaningCards);
        Assert.Equal(20, c.SuccessWindowSize);
        Assert.Equal(new RequeueWindow(2, 4), c.LetterRequeue);
        Assert.Equal(24, c.MaxTasks);
        Assert.Equal(new PlanStep("E04", SupportLevel.L1), c.NewLetterSteps[^1]);
        Assert.Equal(new PlanStep("E07", SupportLevel.L1), c.EndReturnLetter);
        Assert.Equal(2, c.MaxRequeuesPerItem);
        Assert.Equal(SupportLevel.L3, c.LevelNewWord);
        Assert.Equal(SupportLevel.L3, c.LevelPhrase);
        Assert.Equal(SupportLevel.L1, c.LevelDictation);
        Assert.Equal(SupportLevel.L1, c.LevelMeaning);
        Assert.Equal(SupportLevel.L1, c.LevelRead);
        Assert.Equal(SupportLevel.L1, c.LevelReviewLetterFloor);
    }

    [Fact]
    public void Same_input_gives_identical_json_and_another_seed_can_change_word_choice()
    {
        var (words, phrases, order) = RealPack();
        var know = new PlanKnowledge { Letters = Letters(Today.AddDays(-9), "a", "i", "t", "n") };
        PlanningInput Make(ulong seed) => Input(know, words, phrases, order, seed);
        Assert.Equal(Json(Plan(Make(5))), Json(Plan(Make(5))));
        var picks = Enumerable.Range(1, 30).Select(s => string.Join(',', Of(Plan(Make((ulong)s)), "E37").Select(t => t.Target.Value))).ToHashSet();
        Assert.True(picks.Count > 1);
    }

    [Fact]
    public void Plan_survives_json_round_trip()
    {
        var (words, phrases, order) = RealPack();
        SessionPlan plan = Plan(Input(new PlanKnowledge { Letters = Letters(Today.AddDays(-3), "a", "i", "t") }, words, phrases, order));
        SessionPlan back = JsonSerializer.Deserialize(Json(plan), LessonJsonContext.Default.SessionPlan)!;
        Assert.Equal(Json(plan), Json(back));
        Assert.Equal(plan.Tasks.Count, back.Tasks.Count);
    }

    [Fact]
    public void First_session_is_the_new_letter_steps_and_return_without_words_on_the_real_pack()
    {
        var (words, phrases, order) = RealPack();
        SessionPlan plan = Plan(Input(null, words, phrases, order));
        Assert.Equal(["E01", "E02", "E03", "E04", "E04", "E07"], Codes(plan));
        Assert.All(plan.Tasks, t => Assert.Equal(new ItemRef(ItemKind.Letter, "a", Style), t.Target));
        Assert.Equal([SupportLevel.L4, SupportLevel.L4, SupportLevel.L3, SupportLevel.L2, SupportLevel.L1, SupportLevel.L1], plan.Tasks.Select(t => t.Level));
        Assert.All(plan.Tasks.Take(5), t =>
        {
            Assert.Equal(ScenarioMode.FirstEncounter, t.Scenario);
            Assert.Equal(TaskOrigin.FirstEncounter, t.Origin);
        });
        Assert.Equal(Enumerable.Range(1, 6), plan.Tasks.Select(t => (int)t.Id.Value));
        Assert.True(plan.Tasks[2].InstantCues);
        Assert.False(plan.Tasks[4].InstantCues);

        // В реальном пакете нет слов только из «a»: фиксируем факт.
        Assert.Empty(Of(plan, "E37"));
    }

    [Fact]
    public void New_words_use_only_introduced_letters_plus_the_new_one()
    {
        var (words, phrases, order) = RealPack();
        var letters = Letters(Today.AddDays(-9), "a", "i");
        int total = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            SessionPlan plan = Plan(Input(new PlanKnowledge { Letters = letters }, words, phrases, order, seed));
            HashSet<char> allowed = ['a', 'i', 't']; // новая буква — третья из порядка
            Assert.Equal("t", plan.Tasks.First(x => x.ExerciseCode == "E01").Target.Value);
            foreach (TaskSpec t in Of(plan, "E37"))
            {
                total++;
                Assert.All(t.Target.Value, ch => Assert.Contains(ch, allowed));
                Assert.Equal(FeedbackPolicyKind.None, t.FeedbackPolicy);
                Assert.Equal(SupportLevel.L3, t.Level);
            }
        }

        Assert.True(total > 0);
    }

    [Fact]
    public void Word_with_not_introduced_letters_is_never_offered_and_is_noted()
    {
        PlanWord[] words = [Word("ab"), Word("abz"), Word("zzz")];
        SessionPlan plan = Plan(Input(new PlanKnowledge { Letters = Letters(Today.AddDays(-1), "a") }, words, order: ["b"]));
        Assert.Equal(["ab"], Of(plan, "E37").Select(t => t.Target.Value));
        Assert.Contains(plan.Notes, n => n.Key == "plan.skipped.words.letters");
    }

    [Fact]
    public void Meaning_overdue_blocks_new_only_above_the_threshold()
    {
        PlanWord[] words = [Word("ab"), Word("ba")];
        PlanKnowledge Know(int due) => new()
        {
            Letters = Letters(Today.AddDays(-9), "a", "b"),
            Cards = [.. Enumerable.Range(0, due).Select(i => Card(CardKind.RecallMeaningWord, $"word/m{i}", Today.AddDays(-1)))],
        };

        SessionPlan atLimit = Plan(Input(Know(6), words, order: ["a", "b", "c"]));
        Assert.Contains("E01", Codes(atLimit));
        Assert.DoesNotContain(atLimit.Notes, n => n.Key == "plan.noNew.overdueMeaning");

        // Перегрузка карточками значения останавливает только новые слова, новая буква вводится (М §14, §8.5).
        SessionPlan over = Plan(Input(Know(7), words, order: ["a", "b", "c"]));
        Assert.Contains("E01", Codes(over));
        Assert.DoesNotContain("E37", Codes(over));
        Assert.Contains(over.Notes, n => n.Key == "plan.noNew.overdueMeaning");
    }

    [Fact]
    public void Review_above_the_threshold_blocks_all_new_and_keeps_every_review_task()
    {
        SessionPlanConfig c = Config();
        var letters = Enumerable.Range(0, 10).Select(i => ((char)('a' + i)).ToString()).ToArray();
        PlanKnowledge know = new()
        {
            Letters = Letters(Today.AddDays(-9), letters),
            Cards = [.. letters.Select((l, i) => Card(CardKind.WriteSoundCursive, LetterId(l), Today.AddDays(-i - 1)))],
        };
        SessionPlan plan = Plan(Input(know, [Word("ab")], order: ["z"]), c);
        TaskSpec[] review = [.. plan.Tasks.TakeWhile(t => t.Origin == TaskOrigin.Plan)];
        Assert.Equal(10, review.Length); // повторение не теряется молча
        Assert.True(review.Length > c.MaxSeparateReviewTasks);
        Assert.Equal("j", review[0].Target.Value); // самая давняя просрочка первой
        Assert.DoesNotContain("E01", Codes(plan));
        Assert.DoesNotContain("E37", Codes(plan));
        Assert.Contains(plan.Notes, n => n is { Key: "plan.noNew.reviewLoad", Item: "10" });

        // На пороге новое вводится.
        PlanKnowledge atLimit = know with { Cards = [.. know.Cards.Take(c.MaxSeparateReviewTasks)] };
        Assert.Contains("E01", Codes(Plan(Input(atLimit, order: ["z"]), c)));
    }

    [Fact]
    public void Levels_come_from_configuration()
    {
        SessionPlanConfig c = Config() with
        {
            LevelNewWord = SupportLevel.L2,
            LevelPhrase = SupportLevel.L2,
            LevelDictation = SupportLevel.L0,
            LevelRead = SupportLevel.L0,
        };
        var introduced = new Dictionary<string, DateOnly> { ["aa"] = Today.AddDays(-8), ["ab"] = Today.AddDays(-7), ["ba"] = Today.AddDays(-6) };
        PlanKnowledge know = new() { Letters = Letters(Today.AddDays(-9), "a", "b"), IntroducedWords = introduced };
        SessionPlan plan = Plan(Input(know, [Word("aa"), Word("ab"), Word("ba"), Word("bb")], [new PlanPhrase("p", "ab")], order: ["c"]), c);
        Assert.All(Of(plan, "E37"), t => Assert.Equal(SupportLevel.L2, t.Level));
        Assert.All(Of(plan, "E21"), t => Assert.Equal(SupportLevel.L2, t.Level));
        Assert.All(Of(plan, "E16"), t => Assert.Equal(SupportLevel.L0, t.Level));
        Assert.All(Of(plan, "E14"), t => Assert.Equal(SupportLevel.L0, t.Level));
        Assert.NotEmpty(Of(plan, "E37"));
        Assert.NotEmpty(Of(plan, "E16"));
        Assert.NotEmpty(Of(plan, "E21"));
        Assert.NotEmpty(Of(plan, "E14"));
    }

    [Fact]
    public void Word_with_a_learning_letter_is_copied_but_not_dictated()
    {
        // b — «изучается»: слово с ней допускается в E37 (копия), но не в диктант E16 (М §8.4, п. 5).
        var letters = LettersWith(MasteryStatus.Familiar, Today.AddDays(-9), "a");
        letters["b"] = new LetterKnowledge(MasteryStatus.Learning, SupportLevel.L2, Today.AddDays(-9));
        PlanKnowledge know = new() { Letters = letters, IntroducedWords = new Dictionary<string, DateOnly> { ["ba"] = Today.AddDays(-5), ["aa"] = Today.AddDays(-5) } };
        SessionPlan plan = Plan(Input(know, [Word("ab"), Word("ba"), Word("aa")], order: ["c"]));
        Assert.Equal(["ab"], Of(plan, "E37").Select(t => t.Target.Value));
        Assert.Equal(["aa"], Of(plan, "E16").Select(t => t.Target.Value));

        // Просроченная запись слова с «изучаемой» буквой тоже не диктуется.
        PlanKnowledge due = know with { Cards = [Card(CardKind.WriteWord, "word/ba", Today.AddDays(-1))] };
        Assert.DoesNotContain("ba", Of(Plan(Input(due, [Word("ba"), Word("aa")], order: ["c"])), "E16").Select(t => t.Target.Value));

        // Буква ниже «изучается» не допускает слово даже в копию.
        var locked = LettersWith(MasteryStatus.Locked, Today.AddDays(-9), "b");
        locked["a"] = letters["a"];
        Assert.Empty(Of(Plan(Input(new PlanKnowledge { Letters = locked }, [Word("ab")], order: ["c"])), "E37"));
    }

    [Theory]
    [InlineData(14, 6, true)]
    [InlineData(15, 5, false)]
    public void Low_success_in_the_window_blocks_new(int correct, int wrong, bool blocked)
    {
        AttemptOutcome[] outcomes = [.. Enumerable.Repeat(AttemptOutcome.Correct, correct), .. Enumerable.Repeat(AttemptOutcome.Wrong, wrong)];
        SessionPlan plan = Plan(Input(new PlanKnowledge { RecentOutcomes = outcomes }));
        Assert.Equal(blocked, !Codes(plan).Contains("E01"));
        Assert.Equal(blocked, plan.Notes.Any(n => n.Key == "plan.noNew.lowSuccess"));
    }

    [Fact]
    public void Success_window_uses_latest_outcomes_counts_slow_as_correct_and_ignores_not_applicable()
    {
        // Старые ошибки вытеснены окном; 20 последних: 10 верно + 5 медленно + 5 неприменимо не считается → 15 оценённых < окна.
        AttemptOutcome[] old = [.. Enumerable.Repeat(AttemptOutcome.Wrong, 10)];
        AttemptOutcome[] recent = [.. Enumerable.Repeat(AttemptOutcome.Correct, 15), .. Enumerable.Repeat(AttemptOutcome.Slow, 5)];
        Assert.Contains("E01", Codes(Plan(Input(new PlanKnowledge { RecentOutcomes = [.. old, .. recent] }))));

        // Меньше окна оценённых исходов: правило не действует, даже если все ошибки.
        AttemptOutcome[] few = [.. Enumerable.Repeat(AttemptOutcome.Wrong, 19), .. Enumerable.Repeat(AttemptOutcome.NotApplicable, 5)];
        Assert.Contains("E01", Codes(Plan(Input(new PlanKnowledge { RecentOutcomes = few }))));
    }

    [Fact]
    public void New_words_respect_session_cap_and_theme_cap()
    {
        SessionPlanConfig c = Config();
        PlanKnowledge know = new() { Letters = Letters(Today.AddDays(-9), "a", "b") };
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var words = Synthetic(12, i => [i % 2 == 0 ? "t1" : "t2"]);
            SessionPlan plan = Plan(Input(know, words, order: ["c"], seed: seed), c);
            TaskSpec[] fresh = [.. Of(plan, "E37")];
            Assert.True(fresh.Length <= c.NewWordsPerSession);
            Assert.All(Themes, theme =>
                Assert.True(fresh.Count(t => words.First(w => w.Text == t.Target.Value).Themes.Contains(theme)) <= c.MaxNewPerTheme));
        }

        // Одна тема на все слова: не больше maxNewPerTheme.
        SessionPlan one = Plan(Input(know, Synthetic(12, _ => ["same"]), order: ["c"]), c);
        Assert.Equal(Math.Min(c.MaxNewPerTheme, c.NewWordsPerSession), Of(one, "E37").Count());
    }

    [Fact]
    public void Weekly_cap_stops_new_words()
    {
        SessionPlanConfig c = Config();
        var introduced = Enumerable.Range(0, c.NewWordsPerWeek).ToDictionary(i => $"old{i}", _ => Today.AddDays(-3));
        PlanKnowledge know = new() { Letters = Letters(Today.AddDays(-9), "a", "b"), IntroducedWords = introduced };
        SessionPlan plan = Plan(Input(know, Synthetic(6, _ => ["t"]), order: ["c"]), c);
        Assert.Empty(Of(plan, "E37"));
        Assert.Contains(plan.Notes, n => n.Key == "plan.noNew.weekCap");

        // Знакомства старше 7 дней в недельный счёт не входят.
        var old = introduced.ToDictionary(kv => kv.Key, _ => Today.AddDays(-7));
        SessionPlan again = Plan(Input(know with { IntroducedWords = old }, Synthetic(6, _ => ["t"]), order: ["c"]), c);
        Assert.NotEmpty(Of(again, "E37"));
    }

    [Fact]
    public void Review_goes_first_in_due_order_with_levels_and_skips_todays_items()
    {
        var letters = Letters(Today.AddDays(-9), "a", "b", "c");
        letters["a"] = new LetterKnowledge(MasteryStatus.Familiar, SupportLevel.L3, Today.AddDays(-9));
        letters["b"] = new LetterKnowledge(MasteryStatus.Familiar, SupportLevel.L0, Today.AddDays(-9));
        letters["c"] = new LetterKnowledge(MasteryStatus.Learning, SupportLevel.L2, Today);
        PlanWord[] words = [Word("ab"), Word("ba")];
        PlanKnowledge know = new()
        {
            Letters = letters,
            IntroducedWords = new Dictionary<string, DateOnly> { ["ab"] = Today.AddDays(-5), ["ba"] = Today.AddDays(-5) },
            Cards =
            [
                Card(CardKind.WriteSoundCursive, LetterId("a"), Today.AddDays(-1)),
                Card(CardKind.WriteSoundCursive, LetterId("b"), Today.AddDays(-3)),
                Card(CardKind.WriteSoundCursive, LetterId("c"), Today.AddDays(-5)),
                Card(CardKind.WriteWord, "word/ab", Today.AddDays(-2)),
                Card(CardKind.RecallMeaningWord, "word/ba", Today),
                Card(CardKind.RecallMeaningWord, "word/missing", Today.AddDays(-4)),
                Card(CardKind.WriteSoundCursive, LetterId("a").Replace("/a", "/q", StringComparison.Ordinal), Today.AddDays(1)),
            ],
        };
        SessionPlan plan = Plan(Input(know, words, order: ["d"]));
        TaskSpec[] review = [.. plan.Tasks.TakeWhile(t => t.Origin == TaskOrigin.Plan)];
        Assert.Equal(["E04", "E16", "E04", "E39"], review.Select(t => t.ExerciseCode));
        Assert.Equal(["b", "ab", "a", "ba"], review.Select(t => t.Target.Value));
        Assert.Equal([SupportLevel.L1, SupportLevel.L1, SupportLevel.L3, SupportLevel.L1], review.Select(t => t.Level));
        Assert.Equal(FeedbackPolicyKind.StopOnly, review[1].FeedbackPolicy);
        Assert.Equal(FeedbackPolicyKind.RevealAnswer, review[3].FeedbackPolicy);
        Assert.Equal(new ItemRef(ItemKind.Word, "ab", null), review[1].Target);
        Assert.Equal("E01", plan.Tasks[review.Length].ExerciseCode);
    }

    [Fact]
    public void Dictations_read_and_phrase_use_introduced_material()
    {
        SessionPlanConfig c = Config();
        PlanWord[] words = [Word("aa"), Word("ab"), Word("ba"), Word("bb"), Word("cc"), Word("ac")];
        var introduced = new Dictionary<string, DateOnly>
        {
            ["aa"] = Today.AddDays(-8),
            ["ab"] = Today.AddDays(-7),
            ["ba"] = Today.AddDays(-6),
            ["bb"] = Today.AddDays(-5),
        };
        PlanKnowledge know = new() { Letters = Letters(Today.AddDays(-9), "a", "b"), IntroducedWords = introduced };
        PlanPhrase[] phrases = [new("p-ab", "a ab"), new("p-az", "a az"), new("p-aa", "aa b")];
        SessionPlan plan = Plan(Input(know, words, phrases, order: ["c"]), c);

        Assert.Equal(["aa", "ab"], Of(plan, "E16").Select(t => t.Target.Value)); // самые давно введённые
        Assert.All(Of(plan, "E16"), t => Assert.Equal(FeedbackPolicyKind.StopOnly, t.FeedbackPolicy));
        Assert.Single(Of(plan, "E14"));
        Assert.Contains(Of(plan, "E14").Single().Target.Value, introduced.Keys);
        TaskSpec phrase = Of(plan, "E21").Single();
        Assert.Equal(new ItemRef(ItemKind.Phrase, "p-aa", Style), phrase.Target); // порядок по Id: p-aa раньше p-ab; p-az запрещена буквой z
    }

    [Fact]
    public void Phrase_skips_done_and_needs_letters_and_read_needs_enough_words()
    {
        PlanKnowledge know = new() { Letters = Letters(Today.AddDays(-9), "a", "b"), DonePhrases = new HashSet<string> { "p1" } };
        PlanPhrase[] phrases = [new("p1", "ab"), new("p2", "abz"), new("p3", "ba")];
        SessionPlan plan = Plan(Input(know, [Word("aa"), Word("bb")], phrases, order: ["c"]));
        Assert.Equal("p3", Of(plan, "E21").Single().Target.Value);
        Assert.Empty(Of(plan, "E14")); // введённых слов нет
    }

    [Fact]
    public void Max_tasks_cuts_new_before_review_and_notes_the_review_that_did_not_fit()
    {
        var letters = Enumerable.Range(0, 6).Select(i => ((char)('a' + i)).ToString()).ToArray();
        PlanKnowledge know = new()
        {
            Letters = Letters(Today.AddDays(-9), letters),
            Cards = [.. letters.Select((l, i) => Card(CardKind.WriteSoundCursive, LetterId(l), Today.AddDays(-i - 1)))],
        };

        // 6 повторений + 6 заданий новой буквы > 8: новая буква уходит целиком, повторение цело.
        SessionPlan plan = Plan(Input(know, order: ["z"]), Config() with { MaxTasks = 8 });
        Assert.Equal(6, plan.Tasks.Count);
        Assert.All(plan.Tasks, t => Assert.Equal(TaskOrigin.Plan, t.Origin));
        Assert.Contains(plan.Notes, n => n is { Key: "plan.trimmed", Item: "6" });
        Assert.DoesNotContain(plan.Notes, n => n.Key == "plan.trimmed.review");

        // Потолок меньше повторения: лишнее повторение остаётся просроченным, заметка с числом; самые давние сохранены.
        SessionPlan tight = Plan(Input(know, order: ["z"]), Config() with { MaxTasks = 4 });
        Assert.Equal(4, tight.Tasks.Count);
        Assert.Equal(["f", "e", "d", "c"], tight.Tasks.Select(t => t.Target.Value));
        Assert.Contains(tight.Notes, n => n is { Key: "plan.trimmed.review", Item: "2" });
    }

    [Fact]
    public void Exhausted_letter_order_adds_a_note()
    {
        SessionPlan plan = Plan(Input(new PlanKnowledge { Letters = Letters(Today.AddDays(-1), "a") }, order: ["a"]));
        Assert.Empty(plan.Tasks);
        Assert.Contains(plan.Notes, n => n.Key == "plan.noNew.lettersExhausted");
    }
}
