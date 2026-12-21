using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Application.Lesson;

/// <summary>
/// Шов оценки сценариев поверх порта <see cref="IAttemptEvaluator"/> (§4.1): вызывает оценщика, строит <see cref="AttemptContext"/>,
/// превращает результат в факты через <see cref="AttemptFactsBuilder"/> и выбирает обратную связь (<see cref="SimpleFeedbackChooser"/>).
/// </summary>
/// <remarks>
/// <c>null</c> от порта — «не распознано» (<c>U0</c>): фактов нет, сценарий сам попросит один повтор. Исключение порта и ошибка сборки фактов
/// пишутся в <see cref="ILessonLog"/>; ошибка сборки фактов к тому же даёт <see cref="AttemptAssessment.FactsFailed"/>; при исключении порта попытка получает один факт «не применимо» (низкая уверенность), занятие идёт дальше.
/// Вид карточки берётся из <see cref="ExerciseCards.CardOf"/>; значение шлюза <see cref="AttemptEvaluationInput.Card"/> используется там,
/// где таблица молчит (E09, E38…). Оси исполнения и выбора зачисляет сам <see cref="AttemptFactsBuilder"/> по режиму: обводка и копия — только исполнение
/// (поэтому <see cref="ExerciseCards.ExecutionOnly"/> здесь отдельной обработки не требует).
/// </remarks>
public sealed class AttemptAssessor : IAttemptEvaluationSeam
{
    private readonly IAttemptEvaluator _evaluator;
    private readonly AttemptFactsBuilder _builder;
    private readonly DateOnly _localDate;
    private readonly ILessonLog _log;

    /// <summary>Создаёт шов.</summary>
    /// <param name="evaluator">Порт оценки.</param>
    /// <param name="builder">Сборщик фактов.</param>
    /// <param name="localDate">Локальная дата занятия (<c>attempts.local_date</c>).</param>
    /// <param name="log">Журнал сбоев; <c>null</c> — не писать.</param>
    public AttemptAssessor(IAttemptEvaluator evaluator, AttemptFactsBuilder builder, DateOnly localDate, ILessonLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(builder);
        _evaluator = evaluator;
        _builder = builder;
        _localDate = localDate;
        _log = log ?? NullLessonLog.Instance;
    }

    /// <inheritdoc />
    public async Task<AttemptAssessment> AssessAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(ink);
        ItemId target;
        AttemptContext context;
        CardKind? tableCard;
        try
        {
            target = LessonItems.IdOf(task.Target);
            tableCard = ExerciseCards.CardOf(task.ExerciseCode, task.Target.Kind);
            context = new AttemptContext
            {
                ExerciseCode = task.ExerciseCode,
                Mode = LessonItems.ModeOf(mode),
                Target = target,
                Level = task.Level,
                LetterContext = task.Target.Kind is ItemKind.Letter or ItemKind.Capital ? LetterContext.Isolated : null,
                MeasurementOnly = task.MeasurementOnly,
                Experiments = task.Experiments,
            };
        }
        catch (InvalidOperationException ex)
        {
            _log.Warn("lesson.assess.badTarget", ex.Message);
            return AttemptAssessment.None;
        }

        EvaluatedAttempt? evaluated;
        bool failed = false;
        try
        {
            evaluated = await _evaluator.EvaluateAsync(task, ink, mode, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Warn("lesson.evaluator.failed", ex.Message);
            evaluated = null;
            failed = true;
        }

        if (evaluated is null && !failed)
        {
            return AttemptAssessment.None;   // U0: оценки нет, сценарий сам попросит один повтор
        }

        AttemptEvaluationInput input;
        IReadOnlyList<EvaluatedFinding> findings;
        AttemptStatusExtras targetExtras;
        if (evaluated is null)
        {
            if (tableCard is not { } card)
            {
                return AttemptAssessment.None;
            }

            input = new AttemptEvaluationInput
            {
                LocalDate = _localDate,
                Recognized = false,
                Confidence = Confidence.Low,
                Card = card,
                Target = new ElementEvaluation { Item = target },
            };
            findings = [];
            targetExtras = new AttemptStatusExtras { Mode = context.Mode };
        }
        else
        {
            input = evaluated.Input with { LocalDate = _localDate, Card = tableCard ?? evaluated.Input.Card };
            findings = evaluated.Findings;
            targetExtras = evaluated.Extras with { Mode = context.Mode };
        }

        ImmutableArray<AttemptFacts> facts;
        try
        {
            facts = _builder.Build(context, input);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            // Сбой — не «не распознано»: пишем в журнал и помечаем результат, чтобы сервис отличил его от U0.
            _log.Warn("lesson.facts.failed", ex.Message);
            return AttemptAssessment.None with { FactsFailed = true };
        }

        AttemptStatusExtras[] extras = [.. facts.Select(f => ExtrasFor(f, input, targetExtras, context.Mode))];
        FeedbackPlan? plan = SimpleFeedbackChooser.Choose(task.FeedbackPolicy, input.Recognized, input.Confidence, facts, findings);
        return new AttemptAssessment(facts, plan) { Extras = extras };
    }

    private static AttemptStatusExtras ExtrasFor(AttemptFacts fact, AttemptEvaluationInput input, AttemptStatusExtras targetExtras, AttemptMode mode)
    {
        if (!fact.Implicit)
        {
            return targetExtras;
        }

        ElementEvaluation? element = input.Components.FirstOrDefault(c => c.Item == fact.Item);
        return new AttemptStatusExtras { Mode = mode, Form = element?.Form };
    }
}
