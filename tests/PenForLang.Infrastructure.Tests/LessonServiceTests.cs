using System.Collections.Immutable;
using System.Text.Json;
using PenForLang.Application;
using PenForLang.Application.Assets;
using PenForLang.Application.Lesson;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Curriculum.Pack;
using PenForLang.Infrastructure.Storage;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Session;
using PenForLang.Testing;
using PenForLang.Testing.Exercises;

namespace PenForLang.Infrastructure.Tests;

/// <summary>Скриптовый оценщик: «верно, форма 0.9», кроме случаев, когда <c>Fail</c> говорит иное.</summary>
internal sealed class ScriptedEvaluator : IAttemptEvaluator
{
    public Func<TaskSpec, bool> WrongWhen { get; set; } = _ => false;

    public Func<TaskSpec, bool> ThrowWhen { get; set; } = _ => false;

    /// <summary>Подсовывает оценку чужого элемента: сборщик фактов отвергает её (сбой построения фактов, а не хранилища).</summary>
    public Func<TaskSpec, bool> MismatchWhen { get; set; } = _ => false;

    public int Calls { get; private set; }

    public Task<EvaluatedAttempt?> EvaluateAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct)
    {
        Calls++;
        if (ThrowWhen(task))
        {
            throw new InvalidOperationException("scripted failure");
        }

        ItemId item = task.Target.Kind == ItemKind.Phrase ? new ItemId("phrase/" + task.Target.Value) : task.Target.ToItemId();
        bool wrong = WrongWhen(task);
        var errors = wrong ? ImmutableArray.Create(new ErrorFinding("J1", FindingAxis.Execution, true)) : [];
        var findings = wrong ? [new EvaluatedFinding("J1", FindingAxis.Execution, true, false, 1, "fb.j1")] : Array.Empty<EvaluatedFinding>();
        var evaluated = new EvaluatedAttempt(
            new AttemptEvaluationInput
            {
                LocalDate = default,
                Card = CardKind.WriteSoundCursive,
                Target = new ElementEvaluation
                {
                    Item = item,
                    Form = 0.9,
                    FormBand = FormBand.Learning,
                    ProcessAssessed = true,
                    Findings = errors,
                    LetterContext = task.Target.Kind == ItemKind.Letter ? LetterContext.Isolated : null,
                },
            },
            new AttemptStatusExtras { Mode = AttemptMode.Copy, Form = 0.9 },
            findings);
        if (MismatchWhen(task))
        {
            evaluated = evaluated with { Input = evaluated.Input with { Target = evaluated.Input.Target with { Item = new ItemId("letter/zaner-bloser/zz") } } };
        }

        return Task.FromResult<EvaluatedAttempt?>(evaluated);
    }
}

/// <summary>Сквозной стенд: SQLite во временном файле, реальные конфигурация и пакет, скриптовый оценщик, автоматический хост.</summary>
internal sealed class LessonRig : IDisposable
{
    public static readonly DateOnly Day0 = Support.Day0;

    private static readonly Lazy<InMemoryContentSource> Content = new(LoadContent);

    private readonly TempDb _file = new();
    private SqliteProgressDatabase _db;
    private IProgressDatabase? _override;

    private readonly IAssetLog? _assetLog;

    public LessonRig(IAssetLog? assetLog = null)
    {
        _assetLog = assetLog;
        Clock = Support.Clock();
        Config = ConfigLoader.Load(Content.Value);
        PackLoadResult load = PackLoader.Load(Content.Value, "packs/core-en-ru");
        Pack = load.Pack ?? throw new InvalidOperationException(string.Join("; ", load.Errors));
        _db = Support.Open(_file, Clock);
        using (IProgressTransaction tx = _db.Begin())
        {
            ProfileId = Support.NewProfile(tx);
            tx.Commit();
        }

        Service = NewService();
    }

    public FakeClock Clock { get; }

    public ConfigSnapshot Config { get; }

    public ContentPack Pack { get; }

    public long ProfileId { get; }

    public ScriptedEvaluator Evaluator { get; } = new();

    public ListLessonLog Log { get; } = new();

    public AutoExerciseHost Host { get; } = new();

    public LessonService Service { get; private set; }

    public IProgressDatabase Database => _override ?? _db;

    /// <summary>Подменяет базу, с которой работает сервис (обёртка над настоящей SQLite), и пересоздаёт сервис.</summary>
    public void UseDatabase(Func<IProgressDatabase, IProgressDatabase> wrap)
    {
        _override = wrap(_db);
        Service = NewService();
    }

    /// <summary>Настоящая база без обёрток: чтение итогов в тестах.</summary>
    public SqliteProgressDatabase RawDatabase => _db;

    public TempDb File => _file;

    /// <summary>Закрывает и заново открывает базу и сервис: занятие следующего дня строится только от сохранённого.</summary>
    public void Reopen()
    {
        _db.Dispose();
        _db = Support.Open(_file, Clock);
        _override = null;
        Service = NewService();
    }

    /// <summary>Проходит занятие целиком; возвращает выданные задания по порядку и сводку.</summary>
    public async Task<(IReadOnlyList<TaskSpec> Tasks, LessonSummary Summary, LessonSession Session)> RunAsync(DateOnly date, Action<TaskSpec>? beforeTask = null)
    {
        LessonSession session = Service.StartSession(ProfileId, date);
        var issued = new List<TaskSpec>();
        while (session.NextTask() is { } task)
        {
            issued.Add(task);
            beforeTask?.Invoke(task);
            TaskRunResult run = await session.RunTaskAsync(task, Host, CancellationToken.None);
            Assert.Equal(task.Id, run.Result.Task);
            Assert.True(issued.Count < 200, "the lesson does not terminate");
        }

        LessonSummary summary = await session.FinishAsync("completed");
        return (issued, summary, session);
    }

    public IReadOnlyList<StoredAttempt> AllAttempts()
    {
        using IProgressTransaction tx = _db.Begin();
        return [.. tx.Items.All(ProfileId).SelectMany(i => tx.Attempts.History(ProfileId, i.Item)).OrderBy(a => a.Id)];
    }

    public void Dispose()
    {
        _db.Dispose();
        _file.Dispose();
    }

    private LessonService NewService() =>
        new(_override ?? _db, Clock, Config, Pack, Content.Value, Evaluator, new ImmediateExerciseDelay(Clock), Log, _assetLog);

    private static InMemoryContentSource LoadContent()
    {
        string root = Path.Combine(Support.RepoRoot(), "content");
        var source = new InMemoryContentSource();
        foreach (string dir in new[] { "config", "packs", "exercises", "audio" })
        {
            foreach (string file in Directory.GetFiles(Path.Combine(root, dir), "*.json", SearchOption.AllDirectories))
            {
                source.Add(Path.GetRelativePath(root, file).Replace('\\', '/'), System.IO.File.ReadAllText(file));
            }
        }

        return source;
    }
}

public class LessonServiceTests
{
    private static readonly ItemId LetterA = new("letter/zaner-bloser/a");

    [Fact]
    public async Task First_lesson_of_a_new_profile_runs_whole_and_leaves_state_in_the_database()
    {
        using var rig = new LessonRig();

        (IReadOnlyList<TaskSpec> tasks, LessonSummary summary, LessonSession session) = await rig.RunAsync(LessonRig.Day0);

        Assert.Equal("E01", tasks[0].ExerciseCode);
        Assert.Equal(new ItemRef(ItemKind.Letter, "a", new StyleId("zaner-bloser")), tasks[0].Target);
        Assert.Contains(tasks, t => t.ExerciseCode == "E07");
        Assert.Equal(tasks.Count, summary.TasksRun);
        Assert.Empty(rig.Log.Entries);

        using IProgressTransaction tx = rig.Database.Begin();
        ItemProgress a = tx.Items.Get(rig.ProfileId, LetterA)!;
        Assert.Equal(LessonRig.Day0, a.FirstEncounterOn);
        Assert.True(a.DemoShown);
        Assert.NotNull(tx.Cards.Get(rig.ProfileId, LetterA, CardKind.WriteSoundCursive));
        int rows = tx.Attempts.Count(rig.ProfileId);
        Assert.True(rows >= 5, $"rows={rows}: " + string.Join(",", tasks.Select(t => t.ExerciseCode + "/" + t.Origin)));
        Assert.Equal(rows, summary.AttemptsRecorded);

        StoredSession stored = tx.Sessions.Get(session.SessionId)!;
        Assert.Equal("completed", stored.EndReason);
        Assert.NotNull(stored.EndedAt);
        string planJson = Support.ScalarText(rig.File, "SELECT plan_json FROM sessions");
        SessionPlan restored = JsonSerializer.Deserialize(planJson, LessonJsonContext.Default.SessionPlan)!;
        Assert.Equal(session.Plan.Tasks.Count, restored.Tasks.Count);
        Assert.Equal(rig.Config.ConfigHash, Support.ScalarText(rig.File, "SELECT config_hash FROM sessions"));
        Assert.Equal(LessonService.PlannerVersion, Support.ScalarText(rig.File, "SELECT planner_version FROM sessions"));
    }

    [Fact]
    public async Task Empty_asset_manifests_do_not_stop_the_lesson_and_missing_assets_are_in_the_summary()
    {
        var external = new ListAssetLog();
        using var rig = new LessonRig(external);

        (_, LessonSummary summary, _) = await rig.RunAsync(LessonRig.Day0);

        Assert.Equal("completed", summary.EndReason);
        Assert.Contains(summary.MissingAssets, m => m.Kind == MissingAssetKinds.Audio && m.Key.StartsWith("phoneme/", StringComparison.Ordinal));
        Assert.Equal(summary.MissingAssets, external.Items);
        Assert.Equal(summary.MissingAssets.Count, summary.MissingAssets.Distinct().Count());
    }

    [Fact]
    public async Task Second_lesson_on_another_day_is_built_from_the_saved_state()
    {
        using var rig = new LessonRig();
        await rig.RunAsync(LessonRig.Day0);
        rig.Reopen();

        DateOnly day2 = LessonRig.Day0.AddDays(1);
        (IReadOnlyList<TaskSpec> tasks2, _, _) = await rig.RunAsync(day2);

        Assert.Contains(tasks2, t => t.ExerciseCode == "E01" && t.Target.Value == "i");
        Assert.DoesNotContain(tasks2, t => t.ExerciseCode == "E01" && t.Target.Value == "a");

        CardState aCard;
        using (IProgressTransaction tx = rig.Database.Begin())
        {
            aCard = tx.Cards.Get(rig.ProfileId, LetterA, CardKind.WriteSoundCursive)!;
            Assert.NotNull(tx.Items.Get(rig.ProfileId, new ItemId("letter/zaner-bloser/i")));
        }

        // Когда карточка подошла по дате, буква a идёт в повторение (E04), а не как новая.
        DateOnly due = aCard.DueOn > day2 ? aCard.DueOn : day2.AddDays(1);
        LessonSession later = rig.Service.StartSession(rig.ProfileId, due);
        Assert.Contains(later.Plan.Tasks, t => t.ExerciseCode == "E04" && t.Target.Value == "a" && t.Origin == TaskOrigin.Plan);
        Assert.DoesNotContain(later.Plan.Tasks, t => t.ExerciseCode == "E01" && t.Target.Value == "a");
        await later.FinishAsync("aborted");
    }

    [Fact]
    public async Task Letter_only_shown_and_then_the_program_closed_is_offered_as_new_again_and_not_reviewed()
    {
        using var rig = new LessonRig();
        LessonSession first = rig.Service.StartSession(rig.ProfileId, LessonRig.Day0);
        TaskSpec e01 = first.NextTask()!;
        Assert.Equal("E01", e01.ExerciseCode);
        await first.RunTaskAsync(e01, rig.Host, CancellationToken.None);
        await first.FinishAsync("aborted");

        using (IProgressTransaction tx = rig.Database.Begin())
        {
            ItemProgress a = tx.Items.Get(rig.ProfileId, LetterA)!;
            Assert.True(a.DemoShown);
            Assert.True(a.Status < MasteryStatus.Learning);
            Assert.Null(tx.Cards.Get(rig.ProfileId, LetterA, CardKind.WriteSoundCursive));
        }

        rig.Reopen();
        LessonSession second = rig.Service.StartSession(rig.ProfileId, LessonRig.Day0.AddDays(1));

        Assert.Contains(second.Plan.Tasks, t => t.ExerciseCode == "E01" && t.Target.Value == "a");
        Assert.DoesNotContain(second.Plan.Tasks, t => t.Origin == TaskOrigin.Plan && t.ExerciseCode == "E04" && t.Target.Value == "a");
        Assert.DoesNotContain(second.Plan.Tasks, t => t.ExerciseCode is "E37" or "E16");
        Assert.DoesNotContain(second.Plan.Tasks, t => t.Target.Value == "i");
        await second.FinishAsync("aborted");
    }

    [Fact]
    public async Task A_wrong_attempt_puts_the_same_task_back_two_to_four_tasks_later()
    {
        using var rig = new LessonRig();
        rig.Evaluator.WrongWhen = t => t.ExerciseCode == "E02" && t.Origin != TaskOrigin.Requeue;

        (IReadOnlyList<TaskSpec> tasks, _, _) = await rig.RunAsync(LessonRig.Day0);

        int failed = tasks.ToList().FindIndex(t => t.ExerciseCode == "E02");
        int again = tasks.ToList().FindIndex(t => t.Origin == TaskOrigin.Requeue && t.ExerciseCode == "E02" && t.Target == tasks[failed].Target);
        Assert.True(failed >= 0);
        // «Через 2–4 задания»: между провалом и повтором 2–4 других задания (повторы других заданий, вставленные позже, не считаются).
        Assert.True(again > failed);
        Assert.InRange(tasks.Skip(failed + 1).Take(again - failed - 1).Count(t => t.Origin != TaskOrigin.Requeue), 2, 4);

        Assert.Contains(rig.AllAttempts(), a => a.Record.Facts.Outcome == AttemptOutcome.Wrong && a.Record.Facts.Item == LetterA);
        Assert.Contains(rig.AllAttempts(), a => a.Record.Facts.Outcome != AttemptOutcome.Wrong && a.Record.Facts.ExerciseCode == "E02");
    }

    [Fact]
    public async Task Evaluator_failure_is_logged_and_the_lesson_completes_with_a_not_applicable_attempt()
    {
        using var rig = new LessonRig();
        rig.Evaluator.ThrowWhen = t => t.ExerciseCode == "E03";

        (IReadOnlyList<TaskSpec> tasks, LessonSummary summary, _) = await rig.RunAsync(LessonRig.Day0);

        Assert.Contains(tasks, t => t.ExerciseCode == "E07");
        Assert.Equal("completed", summary.EndReason);
        Assert.Contains(rig.Log.Entries, e => e.Key == "lesson.evaluator.failed");
        Assert.Contains(rig.AllAttempts(), a => a.Record.Facts.ExerciseCode == "E03" && a.Record.Facts.Outcome == AttemptOutcome.NotApplicable);
    }

    [Fact]
    public async Task Scenario_failure_does_not_crash_the_lesson()
    {
        using var rig = new LessonRig();
        LessonSession session = rig.Service.StartSession(rig.ProfileId, LessonRig.Day0);
        TaskSpec first = session.NextTask()!;
        var host = new ExplodingHost();

        TaskRunResult run = await session.RunTaskAsync(first, host, CancellationToken.None);

        Assert.Empty(run.Result.Attempts);
        Assert.Contains(rig.Log.Entries, e => e.Key == "lesson.scenario.failed");
        Assert.NotNull(session.NextTask());   // занятие продолжается
    }

    [Fact]
    public async Task Pauses_between_strokes_are_stored_with_the_attempt_and_reloaded_on_the_next_open()
    {
        using var rig = new LessonRig();
        rig.Host.InkFactory = _ =>
        {
            InkAttempt empty = ScriptedExerciseHost.Ink();
            InkStroke S(int index, long from, long to) => new(index, [Sample(from), Sample(to)]);
            return empty with { Strokes = [S(0, 0, 100_000), S(1, 500_000, 600_000), S(2, 650_000, 700_000)] };   // паузы 400 мс и 50 мс
        };

        await rig.RunAsync(LessonRig.Day0);
        rig.Reopen();

        using IProgressTransaction tx = rig.Database.Begin();
        PauseLedger ledger = tx.Pauses.Load(rig.ProfileId, PauseLedgerConfig.FromSnapshot(rig.Config));
        ImmutableArray<int> samples = ledger.Samples(PauseKind.Letter);
        Assert.NotEmpty(samples);
        Assert.All(samples, s => Assert.Equal(400, s));   // 50 мс короче порога внутри слова и отброшена
    }

    [Fact]
    public async Task Several_days_reach_words_meaning_cards_give_up_and_choice_attempts()
    {
        using var rig = new LessonRig();
        rig.Host.ChoiceLatencyMs = 900;
        var seenCodes = new HashSet<string>();
        for (int day = 0; day < 12; day++)
        {
            rig.Reopen();
            (IReadOnlyList<TaskSpec> tasks, _, _) = await rig.RunAsync(
                LessonRig.Day0.AddDays(day),
                t => rig.Host.InkFactory = t.ExerciseCode == "E39"
                    ? _ => ScriptedExerciseHost.Ink(InkCompletion.GiveUp)
                    : _ => ScriptedExerciseHost.Ink());
            seenCodes.UnionWith(tasks.Select(t => t.ExerciseCode));
        }

        Assert.Empty(rig.Log.Entries);
        Assert.Contains("E37", seenCodes);
        Assert.Contains("E39", seenCodes);
        Assert.Contains("E14", seenCodes);

        IReadOnlyList<StoredAttempt> attempts = rig.AllAttempts();
        Assert.Contains(attempts, a => a.Record.Facts is { Card: CardKind.WriteWord, ExerciseCode: "E37" });
        Assert.Contains(attempts, a => a.Record.Facts is { Card: CardKind.RecallMeaningWord, GaveUp: true, Outcome: AttemptOutcome.Wrong });
        StoredAttempt choice = attempts.First(a => a.Record.Facts.Card == CardKind.ReadWord);
        Assert.Equal(AxisOutcome.Ok, choice.Record.Facts.Selection);
        Assert.Equal(AxisOutcome.NotCredited, choice.Record.Facts.Execution);
        Assert.Equal(900, choice.Record.Facts.LatencyMs);

        using IProgressTransaction tx = rig.Database.Begin();
        Assert.Contains(tx.Cards.All(rig.ProfileId), c => c.Kind == CardKind.RecallMeaningWord);
    }

    private static PenSample Sample(long timeUs) => new(timeUs, 0, 0, 0.5f, 0, 0, PenPhase.Move, PenButtons.None, SampleFlags.None, 1);

    private sealed class ExplodingHost : IExerciseHost
    {
        public bool ShowAgainRequested => false;

        public Task PresentAsync(StimulusSpec stimulus, ScaffoldSpec scaffold, CancellationToken ct) => throw new InvalidOperationException("screen is gone");

        public Task WaitContinueAsync(ContinueSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task<InkAttempt> CaptureInkAsync(InkCaptureSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task<ChoiceResponse> CaptureChoiceAsync(ChoiceSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task<TileResponse> CaptureTilesAsync(TileSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task<SelfAssessResponse> CaptureSelfAssessAsync(SelfAssessSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task<SelfMarkResponse> CaptureSelfMarkAsync(SelfMarkSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task<ConfirmResponse> CaptureConfirmAsync(ConfirmSpec spec, CancellationToken ct) => throw new InvalidOperationException();

        public Task ShowFeedbackAsync(PenForLang.Lesson.Feedback.FeedbackPlan plan, CancellationToken ct) => throw new InvalidOperationException();

        public Task ShowLiveCueAsync(PenForLang.Lesson.Feedback.LiveCue cue, CancellationToken ct) => throw new InvalidOperationException();
    }
}
