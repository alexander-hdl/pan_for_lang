using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;

namespace PenForLang.Lesson.Exercises;

// Шаги — методы экземпляра намеренно (контракт §5.4: сценарий получает ExerciseSteps; шаги с часами и ожиданием не статичны).
#pragma warning disable CA1822

/// <summary>
/// Общие шаги, из которых собираются сценарии (ARCHITECTURE.md §5.1): показ эталона, ожидание, спецификация письма,
/// «письмо → оценка → обратная связь», итог. Состояния нет: время — через <see cref="IClock"/>, ожидание — через <see cref="IExerciseDelay"/>.
/// В T1.25 — только шаги, нужные образцам; остальные (<c>TraceAttempts</c>, <c>CopyAttempts</c>, <c>WriteFromAudio</c>…) добавляют T1.26–T1.29.
/// </summary>
public sealed class ExerciseSteps
{
    private readonly IClock _clock;
    private readonly IExerciseDelay _delay;

    /// <summary>Создаёт набор шагов.</summary>
    public ExerciseSteps(IClock clock, IExerciseDelay delay)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(delay);
        _clock = clock;
        _delay = delay;
    }

    /// <summary>Текущее время по <see cref="IClock"/>.</summary>
    public DateTimeOffset Now => _clock.UtcNow;

    /// <summary>Ожидание (пауза «по памяти»).</summary>
    public Task WaitAsync(TimeSpan duration, CancellationToken ct) => _delay.DelayAsync(duration, ct);

    /// <summary>
    /// Демонстрация (E01): анимация эталона вместе с печатным написанием — один <see cref="StimulusSet"/>, затем «Дальше».
    /// </summary>
    public async Task DemonstrateAsync(TaskSpec task, IExerciseHost host, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(host);
        var set = new StimulusSet(
        [
            new AnimateModel(task.Target, Arrows: true, Numbers: true, LabelKey: null, HighlightJoinIndex: null, Slow: false),
            new ShowPrinted(task.Target, VisibleWhileWriting: false),
        ]);
        do
        {
            await host.PresentAsync(set, ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            await host.WaitContinueAsync(new ContinueSpec(ShowAgainButton: true), ct).ConfigureAwait(false);
        }
        while (host.ShowAgainRequested);   // «Покажи ещё раз»: тот же показ повторяется
    }

    /// <summary>
    /// Нужно ли остановить серию попыток: набрано не меньше <paramref name="minAttempts"/> зачётных и последняя успешна.
    /// </summary>
    /// <remarks>
    /// Зачётные — все, кроме прерванных (<see cref="InkCompletion.Cancelled"/>: прерывание упражнения или потеря устройства).
    /// Успешная — не «Не помню», с непустыми фактами и без ошибки: попытка без оценки успехом не считается.
    /// «Заново» попытку не расходует: оно продолжает ту же (см. <see cref="AttemptRecord.Restarts"/>).
    /// </remarks>
    public bool PolicySaysStop(IReadOnlyList<AttemptRecord> attempts, int minAttempts, ExerciseContext ctx)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentNullException.ThrowIfNull(ctx);
        AttemptRecord[] counted = [.. attempts.Where(a => a.Completion != InkCompletion.Cancelled)];
        if (counted.Length < minAttempts)
        {
            return false;
        }

        if (counted.Length == 0)
        {
            return true;   // minAttempts == 0: серия может быть пустой
        }

        AttemptRecord last = counted[^1];
        return last.Completion != InkCompletion.GiveUp
            && last.Facts.Count > 0
            && last.Facts.All(f => f.Outcome != AttemptOutcome.Wrong);
    }

    /// <summary>
    /// Спецификация письма: линейки, при необходимости точка старта, политика завершения по виду цели и статистике пауз ребёнка,
    /// живые сигналы только на L4–L2 и при <c>InstantCues</c>.
    /// </summary>
    public InkCaptureSpec InkSpec(TaskSpec task, ExerciseContext ctx, bool startDot, CompletionKind kind)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(ctx);
        CompletionPolicy policy = kind switch
        {
            CompletionKind.Letter => CompletionPolicy.ForLetter(ctx.Pauses, ctx.Completion),
            CompletionKind.Word => CompletionPolicy.ForWord(ctx.Pauses, ctx.Completion),
            CompletionKind.Phrase => CompletionPolicy.ForWord(ctx.Pauses, ctx.Completion) with { Kind = CompletionKind.Phrase },
            _ => throw new ArgumentException("A sequence policy needs a timer: build the InkCaptureSpec with CompletionPolicy.ForSequence.", nameof(kind)),
        };
        return InkSpec(task, startDot, policy, multiline: kind == CompletionKind.Phrase);
    }

    /// <summary>Спецификация письма с готовой политикой (спринты, E39 с «Не помню»).</summary>
    public InkCaptureSpec InkSpec(TaskSpec task, bool startDot, CompletionPolicy policy, bool multiline)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(policy);
        ScaffoldKind kinds = ScaffoldKind.Guides | (startDot ? ScaffoldKind.StartDot : ScaffoldKind.None);
        bool signals = task.InstantCues && task.Level is SupportLevel.L4 or SupportLevel.L3 or SupportLevel.L2;
        return new InkCaptureSpec(task.Target, new ScaffoldSpec(kinds), policy, signals, multiline);
    }

    /// <summary>
    /// «Письмо → оценка → обратная связь» (§4.1). Отменённая попытка и «Не помню» не оцениваются и не штрафуются:
    /// запись несёт <c>Completion</c> и <c>Restarts</c>, фактов и обратной связи нет.
    /// </summary>
    /// <param name="task">Задание.</param>
    /// <param name="ctx">Контекст (шов оценки).</param>
    /// <param name="host">Хост.</param>
    /// <param name="spec">Спецификация письма.</param>
    /// <param name="mode">Режим оценки.</param>
    /// <param name="attemptNo">Номер попытки в задании (с 1).</param>
    /// <param name="ct">Отмена.</param>
    public async Task<AttemptRecord> WriteEvaluateFeedbackAsync(
        TaskSpec task, ExerciseContext ctx, IExerciseHost host, InkCaptureSpec spec, AttemptEvaluationMode mode, int attemptNo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(spec);
        DateTimeOffset startedAt = _clock.UtcNow;
        InkAttempt ink = await host.CaptureInkAsync(spec, ct).ConfigureAwait(false);
        bool showAgainUsed = host.ShowAgainRequested;   // читаем сразу: флаг живёт до следующего шага хоста

        AttemptAssessment assessment = AttemptAssessment.None;
        if (ink.Completion is not (InkCompletion.Cancelled or InkCompletion.GiveUp))
        {
            assessment = await ctx.Evaluation.AssessAsync(task, ink, mode, ct).ConfigureAwait(false);
            if (assessment.Feedback is { } plan)
            {
                await host.ShowFeedbackAsync(plan, ct).ConfigureAwait(false);
            }
        }

        return new AttemptRecord
        {
            Task = task.Id,
            AttemptNo = attemptNo,
            ExerciseCode = task.ExerciseCode,
            Target = task.Target,
            Level = task.Level,
            StartedAt = startedAt,
            Facts = assessment.Facts,
            Extras = assessment.Extras,
            Feedback = assessment.Feedback,
            FactsFailed = assessment.FactsFailed,
            ShowAgainUsed = showAgainUsed,
            Restarts = ink.Restarts,
            Completion = ink.Completion,
        };
    }

    /// <summary>Вид политики завершения для вида цели: буква и заглавная — буква, пара и слово — слово, фраза — фраза.</summary>
    /// <exception cref="ArgumentException">Для вида цели письма нет.</exception>
    public static CompletionKind CompletionKindOf(ItemKind kind) => kind switch
    {
        ItemKind.Letter or ItemKind.Capital => CompletionKind.Letter,
        ItemKind.Pair or ItemKind.Word => CompletionKind.Word,
        ItemKind.Phrase => CompletionKind.Phrase,
        _ => throw new ArgumentException($"Item kind {kind} has no writing completion policy.", nameof(kind)),
    };

    /// <summary>
    /// Серия попыток письма одной и той же спецификации: от <c>range.Min</c> до <c>range.Max</c> попыток, остановка по
    /// <see cref="PolicySaysStop"/>. Попытки добавляются в <paramref name="attempts"/> (чтобы их видел обработчик отмены сценария).
    /// </summary>
    /// <returns><c>false</c>, если серия прервана (попытка <see cref="InkCompletion.Cancelled"/>); иначе <c>true</c>.</returns>
    public async Task<bool> WriteSeriesAsync(
        TaskSpec task, ExerciseContext ctx, IExerciseHost host, AttemptRange range, InkCaptureSpec spec, AttemptEvaluationMode mode,
        List<AttemptRecord> attempts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(attempts);
        for (int i = 0; i < range.Max && !PolicySaysStop(attempts, range.Min, ctx); i++)
        {
            AttemptRecord attempt = await WriteEvaluateFeedbackAsync(task, ctx, host, spec, mode, i + 1, ct).ConfigureAwait(false);
            attempts.Add(attempt);
            if (attempt.Completion == InkCompletion.Cancelled)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Выполняет тело сценария; отмена урока превращается в итог с <see cref="ExerciseEndReason.Interrupted"/>
    /// (с уже сделанными попытками), прочие исключения — ошибки и пробрасываются.
    /// </summary>
    public async Task<ExerciseResult> GuardedAsync(
        TaskSpec task, List<AttemptRecord> attempts, Func<Task<ExerciseResult>> body, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            return await body().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Result(task, attempts, end: ExerciseEndReason.Interrupted);
        }
    }

    /// <summary>Итог упражнения: все попытки, причина окончания, просьбы к планировщику.</summary>
    public ExerciseResult Result(
        TaskSpec task, IReadOnlyList<AttemptRecord> attempts, IReadOnlyList<FollowUpAction>? followUps = null,
        ExerciseEndReason end = ExerciseEndReason.Completed)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(attempts);
        return new ExerciseResult(task.Id, [.. attempts], end, followUps ?? ImmutableArray<FollowUpAction>.Empty);
    }
}
