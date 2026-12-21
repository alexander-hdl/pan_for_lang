using PenForLang.Application.Assets;
using PenForLang.Application.Knowledge;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Session;

namespace PenForLang.Application.Lesson;

/// <summary>Итог запуска задания.</summary>
/// <param name="Task">Задание.</param>
/// <param name="Result">Результат упражнения (его же получил <see cref="SessionRuntime"/>).</param>
/// <param name="Updates">Изменения знаний по записанным фактам задания по порядку записи (включая «Не помню» и выбор E14).</param>
public sealed record TaskRunResult(TaskSpec Task, ExerciseResult Result, IReadOnlyList<FactUpdate> Updates);

/// <summary>Сводка закрытого занятия.</summary>
/// <param name="SessionId">Номер занятия в базе.</param>
/// <param name="EndReason">Причина окончания.</param>
/// <param name="TasksRun">Сколько заданий запущено (повторы считаются отдельно).</param>
/// <param name="AttemptsRecorded">Сколько попыток записано в журнал.</param>
/// <param name="MissingAssets">Какие клипы и картинки в пакете отсутствуют (без повторов).</param>
/// <param name="ErrorKey">Ключ сбоя записи (<c>lesson.save.failed</c>), если занятие перешло в <see cref="LessonStatus.Failed"/>; иначе <c>null</c>.</param>
/// <param name="FactsFailedCount">Сколько попыток осталось без фактов из-за сбоя их построения (не сбой хранилища; занятие шло дальше).</param>
public sealed record LessonSummary(
    long SessionId, string EndReason, int TasksRun, int AttemptsRecorded, IReadOnlyList<MissingAsset> MissingAssets,
    string? ErrorKey = null, int FactsFailedCount = 0);

/// <summary>Состояние занятия.</summary>
public enum LessonStatus
{
    /// <summary>Идёт: задания выдаются, попытки пишутся.</summary>
    Active,

    /// <summary>Сбой записи: попытки больше не пишутся, новых заданий нет (<see cref="LessonSession.ErrorKey"/>). Остаётся таким и после <see cref="LessonSession.FinishAsync"/>.</summary>
    Failed,

    /// <summary>Закрыто без сбоев.</summary>
    Finished,
}

/// <summary>
/// Одно занятие: выдаёт задания рантайму (<see cref="SessionRuntime"/>) и запускает их. Состояние живёт в памяти и в базе;
/// не потокобезопасно — одно задание за раз. Создаётся <see cref="LessonService.StartSession"/>.
/// </summary>
/// <remarks>
/// Запись: после каждой оценённой попытки — одна транзакция (факты → <see cref="KnowledgeUpdater"/>, паузы между штрихами → <c>pause_stats</c>, фиксация).
/// Сбой записи (<see cref="StorageException"/>, <see cref="InvalidOperationException"/>, <see cref="ArgumentException"/>) откатывает транзакцию этой попытки целиком,
/// пишется в <see cref="ILessonLog"/> (<c>lesson.save.failed</c>) и переводит занятие в <see cref="LessonStatus.Failed"/>: дальше состояние молча не копится —
/// <see cref="NextTask"/> возвращает <c>null</c>, <see cref="RunTaskAsync"/> бросает <see cref="LessonFailedException"/>, <see cref="FinishAsync"/> закрывает занятие с причиной <c>failed</c>.
/// Сбой построения фактов — не сбой хранилища: занятие идёт, счётчик в <see cref="LessonSummary.FactsFailedCount"/> растёт.
/// </remarks>
public sealed class LessonSession
{
    private readonly LessonService _svc;
    private readonly SessionRuntime _runtime;
    private readonly HashSet<string> _introducedTexts;
    private readonly CollectingAssetLog _assetLog;
    private PauseLedger _pauses;
    private int _stepsDown;
    private int _tasksRun;
    private int _attemptsRecorded;
    private int _factsFailed;
    private LessonSummary? _summary;
    private List<FactUpdate> _taskUpdates = [];

    internal LessonSession(
        LessonService svc, long profileId, long sessionId, DateOnly localDate, SessionPlan plan, SessionRuntime runtime,
        PauseLedger pauses, HashSet<string> introducedTexts)
    {
        _svc = svc;
        ProfileId = profileId;
        SessionId = sessionId;
        LocalDate = localDate;
        Plan = plan;
        _runtime = runtime;
        _pauses = pauses;
        _introducedTexts = introducedTexts;
        _assetLog = new CollectingAssetLog(svc.ExternalAssetLog);
    }

    /// <summary>Профиль.</summary>
    public long ProfileId { get; }

    /// <summary>Номер занятия в <c>sessions</c>.</summary>
    public long SessionId { get; }

    /// <summary>Локальная дата занятия.</summary>
    public DateOnly LocalDate { get; }

    /// <summary>План занятия, как он записан в <c>plan_json</c> (повторы в нём не отражены).</summary>
    public SessionPlan Plan { get; }

    /// <summary>Журнал отсутствующих ресурсов занятия: его же отдают в <see cref="AudioPlayback"/> и <see cref="ImagePresenter"/> адаптера хоста.</summary>
    public IAssetLog AssetLog => _assetLog;

    /// <summary>Ключ записи в журнале и в <see cref="ErrorKey"/> при сбое сохранения.</summary>
    public const string SaveFailedKey = "lesson.save.failed";

    /// <summary>Состояние занятия: <see cref="LessonStatus.Active"/> до сбоя записи или закрытия.</summary>
    public LessonStatus Status { get; private set; } = LessonStatus.Active;

    /// <summary>Ключ причины сбоя (<c>lesson.save.failed</c>) при <see cref="LessonStatus.Failed"/>; иначе <c>null</c>.</summary>
    public string? ErrorKey { get; private set; }

    /// <summary>Следующее задание; <c>null</c>, если очередь пуста, занятие закрыто или <see cref="Status"/> = <see cref="LessonStatus.Failed"/>.</summary>
    public TaskSpec? NextTask() => Status == LessonStatus.Active ? _runtime.Next() : null;

    /// <summary>
    /// Запускает задание: сценарий из реестра, оценка через шов с записью, затем факты, которых шов не видел
    /// («Не помню» в E39 и выбор в E14). Результат сообщается рантайму (повторы). Ошибка сценария не бросается: задание считается выполненным без попыток.
    /// </summary>
    /// <exception cref="InvalidOperationException">Задание не выдано <see cref="NextTask"/>.</exception>
    /// <exception cref="LessonFailedException">Занятие уже в состоянии <see cref="LessonStatus.Failed"/>: новые задания не запускаются.
    /// Сбой, случившийся внутри этого задания, исключения не даёт: задание дорабатывает, а состояние меняется на <see cref="LessonStatus.Failed"/>.</exception>
    public async Task<TaskRunResult> RunTaskAsync(TaskSpec task, IExerciseHost host, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(host);
        if (Status == LessonStatus.Failed)
        {
            throw new LessonFailedException(ErrorKey ?? SaveFailedKey);
        }

        _taskUpdates = [];
        _tasksRun++;
        ExerciseResult result;
        try
        {
            IExerciseScenario scenario = _svc.Registry.Resolve(task);
            ExerciseContext ctx = BuildContext(task);
            var audited = new AssetAuditHost(host, _svc.Assets, _assetLog, task.Seed);
            result = await scenario.RunAsync(task, ctx, audited, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            result = new ExerciseResult(task.Id, [], ExerciseEndReason.Interrupted, []);
        }
        catch (Exception ex)
        {
            _svc.Log.Warn("lesson.scenario.failed", $"{task.ExerciseCode}: {ex.Message}");
            result = new ExerciseResult(task.Id, [], ExerciseEndReason.Completed, []);
        }

        foreach (AttemptRecord attempt in result.Attempts)
        {
            if (attempt.FactsFailed)
            {
                _factsFailed++;   // в журнал уже написал AttemptAssessor (lesson.facts.failed), второй раз не пишем
            }

            await RecordUnseenAsync(task, attempt).ConfigureAwait(false);
        }

        if (Status == LessonStatus.Active && task.ExerciseCode == "E01" && result.End == ExerciseEndReason.Completed && !task.MeasurementOnly)
        {
            MarkDemoShown(task);
        }

        ItemId? target = TryItemId(task.Target);
        RequeueWindow? requeue = _taskUpdates
            .Where(u => u.Requeue is not null && (target is null || u.Facts.Item == target))
            .Select(u => u.Requeue)
            .LastOrDefault();
        _runtime.Report(result, requeue);
        return new TaskRunResult(task, result, _taskUpdates);
    }

    /// <summary>
    /// Закрывает занятие: пишет <c>sessions.ended_at</c> и причину, сохраняет статистику пауз. Повторный вызов возвращает ту же сводку.
    /// Не бросает сбоев хранилища: если занятие уже в <see cref="LessonStatus.Failed"/>, причиной пишется <c>failed</c> (запись пытается пройти),
    /// а если не удалась запись самого закрытия — занятие переходит в <see cref="LessonStatus.Failed"/>, и сбой виден в <see cref="LessonSummary.ErrorKey"/>.
    /// </summary>
    /// <param name="endReason">Причина окончания (<c>completed</c>, <c>aborted</c>…); при сбое записи заменяется на <c>failed</c>.</param>
    public Task<LessonSummary> FinishAsync(string endReason)
    {
        ArgumentException.ThrowIfNullOrEmpty(endReason);
        if (_summary is null)
        {
            string reason = Status == LessonStatus.Failed ? FailedReason : endReason;
            try
            {
                // Закрытие занятия — отдельная транзакция: причина окончания должна сохраниться, даже если не удалось записать паузы.
                using (IProgressTransaction tx = _svc.Database.Begin())
                {
                    tx.Sessions.End(SessionId, reason, null);
                    tx.Commit();
                }

                using (IProgressTransaction tx = _svc.Database.Begin())
                {
                    tx.Pauses.Save(ProfileId, _pauses, LocalDate);
                    tx.Commit();
                }
            }
            catch (Exception ex) when (ex is StorageException or InvalidOperationException or ArgumentException)
            {
                // Закрытие не записалось (или записалось, а паузы нет): занятие всё равно закрывается в памяти как сбойное.
                reason = FailedReason;
                if (Status == LessonStatus.Failed)
                {
                    _svc.Log.Warn("lesson.finish.failed", ex.Message);   // первый сбой уже записан как lesson.save.failed
                }
                else
                {
                    Fail("finish", ex);
                }
            }

            if (Status == LessonStatus.Active)
            {
                Status = LessonStatus.Finished;
            }

            _summary = new LessonSummary(SessionId, reason, _tasksRun, _attemptsRecorded, _assetLog.Items, ErrorKey, _factsFailed);
        }

        return Task.FromResult(_summary);
    }

    /// <summary>Причина окончания занятия со сбоем записи (<c>sessions.end_reason</c>).</summary>
    public const string FailedReason = "failed";

    /// <summary>Переводит занятие в <see cref="LessonStatus.Failed"/> и пишет в журнал <c>lesson.save.failed</c>.</summary>
    private void Fail(string where, Exception ex)
    {
        _svc.Log.Warn(SaveFailedKey, $"{where}: {ex.Message}");
        Status = LessonStatus.Failed;
        ErrorKey = SaveFailedKey;
    }

    private ExerciseContext BuildContext(TaskSpec task)
    {
        PauseSummary pauses = _pauses.Summary(LessonItems.PauseKindOf(task.Target.Kind));
        int delayMs = _svc.Support.MemoryDelayMs(task.Level) ?? 0;
        return new ExerciseContext
        {
            Knowledge = new KnowledgeView { DefaultMemoryDelay = TimeSpan.FromMilliseconds(delayMs) },
            Params = _svc.Params,
            SessionInk = new SessionInkMemory(),
            Hints = new HintHistory(),
            Pauses = new PauseStats(pauses.Samples, pauses.Median),
            Curriculum = BuildCurriculum(task),
            Completion = _svc.Completion,
            Evaluation = new SavingSeam(this, new AttemptAssessor(_svc.Evaluator, _svc.FactsBuilder, LocalDate, _svc.Log)),
        };
    }

    private CurriculumView BuildCurriculum(TaskSpec task)
    {
        if (task.ExerciseCode != "E14" || task.Target.Kind != ItemKind.Word || !_svc.Translations.TryGetValue(task.Target.Value, out string? correct))
        {
            return new CurriculumView();
        }

        int needed = _svc.Params.For<ReadWordParams>("E14").OptionCount - 1;
        IEnumerable<string> pool = _introducedTexts.Concat(_svc.Words.Select(w => w.Text));
        string[] distractors =
        [
            .. pool
                .Where(t => t != task.Target.Value && _svc.Translations.TryGetValue(t, out string? tr) && tr != correct)
                .Distinct(StringComparer.Ordinal)
                .Select(t => _svc.Translations[t])
                .Distinct(StringComparer.Ordinal),
        ];

        // Введённые слова идут раньше прочих; внутри каждой группы порядок задаёт хеш от зерна задания.
        string[] introduced = [.. distractors.Where(d => _introducedTexts.Any(t => _svc.Translations.GetValueOrDefault(t) == d)).OrderBy(d => LessonService.Fnv1a64(task.Seed, d)).ThenBy(d => d, StringComparer.Ordinal)];
        string[] others = [.. distractors.Except(introduced).OrderBy(d => LessonService.Fnv1a64(task.Seed, d)).ThenBy(d => d, StringComparer.Ordinal)];
        return new CurriculumView
        {
            DistractorsByWord = new Dictionary<string, WordChoiceSet>(StringComparer.Ordinal)
            {
                [task.Target.Value] = new WordChoiceSet(correct, [.. introduced.Concat(others).Take(needed)]),
            },
        };
    }

    private static ItemId? TryItemId(ItemRef target)
    {
        try
        {
            return LessonItems.IdOf(target);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Демонстрация (E01) попыток письма не даёт, поэтому фактов нет, а правила статуса требуют <c>demo_shown</c>: отмечаем его отдельной транзакцией
    /// и заводим <c>item_state</c> элемента (дата первой встречи — дата занятия).
    /// </summary>
    private void MarkDemoShown(TaskSpec task)
    {
        try
        {
            if (TryItemId(task.Target) is not { } item)
            {
                return;
            }

            using IProgressTransaction tx = _svc.Database.Begin();
            ItemProgress progress = tx.Items.Get(ProfileId, item) ?? ItemProgress.New(item, SupportLevel.L4);
            tx.Items.Save(ProfileId, progress with { DemoShown = true, FirstEncounterOn = progress.FirstEncounterOn ?? LocalDate, LastSeen = LocalDate });
            tx.Commit();
        }
        catch (Exception ex) when (ex is StorageException or InvalidOperationException or ArgumentException)
        {
            Fail($"{task.ExerciseCode} demo", ex);
        }
    }

    /// <summary>Записывает факты попытки, которых шов оценки не видел: «Не помню» (E39) и выбор (E14).</summary>
    private Task RecordUnseenAsync(TaskSpec task, AttemptRecord attempt)
    {
        try
        {
            if (TryItemId(task.Target) is not { } item || ExerciseCards.CardOf(task.ExerciseCode, task.Target.Kind) is not { } card)
            {
                return Task.CompletedTask;
            }

            var element = new ElementEvaluation { Item = item };
            if (attempt.Completion == InkCompletion.GiveUp && card == CardKind.RecallMeaningWord)
            {
                AttemptContext context = Context(task, attempt, AttemptMode.Dictation, item);
                var input = new AttemptEvaluationInput { LocalDate = LocalDate, Card = card, Target = element, GaveUp = true };
                var facts = _svc.FactsBuilder.Build(context, input);
                Save(task, facts, [new AttemptStatusExtras { Mode = AttemptMode.Dictation }], null);
            }
            else if (attempt is { ChosenIndex: not null, ChoiceCorrect: { } correct })
            {
                AttemptContext context = Context(task, attempt, AttemptMode.Memory, item) with { ChoiceCorrect = correct };
                var input = new AttemptEvaluationInput { LocalDate = LocalDate, Card = card, Target = element, LatencyMs = attempt.ChoiceLatencyMs };
                // Выбор не письмо: исполнение не зачисляется.
                var facts = _svc.FactsBuilder.Build(context, input).Select(f => f with { Execution = AxisOutcome.NotCredited }).ToArray();
                Save(task, facts, [new AttemptStatusExtras { Mode = AttemptMode.Memory }], null);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            _factsFailed++;
            _svc.Log.Warn("lesson.facts.failed", $"{task.ExerciseCode}: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private static AttemptContext Context(TaskSpec task, AttemptRecord attempt, AttemptMode mode, ItemId item) => new()
    {
        ExerciseCode = task.ExerciseCode,
        Mode = mode,
        Target = item,
        Level = attempt.Level,
        MeasurementOnly = task.MeasurementOnly,
        Experiments = task.Experiments,
    };

    /// <summary>
    /// Одна транзакция на попытку: знания (<see cref="KnowledgeUpdater.ApplyFacts"/>), карточка значения после первого слова E37, паузы, фиксация.
    /// Сбой — в журнал, изменения транзакции откатываются, ледгер паузы в памяти не меняется, занятие переходит в <see cref="LessonStatus.Failed"/>.
    /// </summary>
    private void Save(TaskSpec task, IReadOnlyList<AttemptFacts> facts, IReadOnlyList<AttemptStatusExtras> extras, InkAttempt? ink)
    {
        if (facts.Count == 0 || Status != LessonStatus.Active)
        {
            return;   // после сбоя записи новые попытки не пишутся и состояние молча не копится
        }

        try
        {
            using IProgressTransaction tx = _svc.Database.Begin();
            var state = new TransactionKnowledgeState(tx, ProfileId, SessionId);
            KnowledgeUpdate update = _svc.Updater.ApplyFacts(state, facts, extras, _svc.Clock.UtcNow, _stepsDown);
            foreach (AttemptFacts fact in facts)
            {
                // Знакомство со словом (E37) заводит карточку значения: item_state слова к этому моменту уже записан.
                if (task.ExerciseCode == "E37" && fact.Card == CardKind.WriteWord && !fact.MeasurementOnly && !fact.Implicit
                    && tx.Cards.Get(ProfileId, fact.Item, CardKind.RecallMeaningWord) is null)
                {
                    tx.Cards.Save(ProfileId, CardState.New(fact.Item, CardKind.RecallMeaningWord, fact.LocalDate));
                }
            }

            PauseLedger ledger = ink is null ? _pauses : _pauses.Add(LessonItems.PauseKindOf(task.Target.Kind), PausesOf(ink));
            tx.Pauses.Save(ProfileId, ledger, LocalDate);
            tx.Commit();
            _pauses = ledger;
            _stepsDown = update.StepsDownThisSession;
            _attemptsRecorded += update.Facts.Count;
            _taskUpdates.AddRange(update.Facts);
        }
        catch (Exception ex) when (ex is StorageException or InvalidOperationException or ArgumentException)
        {
            Fail(task.ExerciseCode, ex);
        }
    }

    /// <summary>Паузы между штрихами внутри попытки, мс; ожидание после последнего штриха не входит (иначе порог растит сам себя).</summary>
    private static IEnumerable<int> PausesOf(InkAttempt ink)
    {
        long? lastEnd = null;
        foreach (InkStroke stroke in ink.Strokes.OrderBy(s => s.Index))
        {
            if (stroke.Samples.IsDefaultOrEmpty)
            {
                continue;
            }

            if (lastEnd is { } end)
            {
                long ms = Math.Max(0, stroke.Samples[0].TimeUs - end) / 1000;
                yield return (int)Math.Min(ms, int.MaxValue);
            }

            lastEnd = stroke.Samples[^1].TimeUs;
        }
    }

    /// <summary>Шов оценки с записью: оценивает попытку и сразу сохраняет её факты.</summary>
    private sealed class SavingSeam(LessonSession owner, AttemptAssessor assessor) : IAttemptEvaluationSeam
    {
        public async Task<AttemptAssessment> AssessAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct)
        {
            AttemptAssessment assessment = await assessor.AssessAsync(task, ink, mode, ct).ConfigureAwait(false);
            owner.Save(task, assessment.Facts, assessment.Extras, ink);
            return assessment;
        }
    }
}
