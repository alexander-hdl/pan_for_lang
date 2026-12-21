using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>
/// Сборщик фактов попытки (ARCHITECTURE.md §4.1, §4.3; М §8.1, §8.3): из <see cref="AttemptContext"/> и результата оценки строит
/// <see cref="AttemptFacts"/> для явной карточки задания и, для слова, факты неявного зачисления составляющим (<c>Implicit = true</c>).
/// Чистая функция: ни часов, ни хранилища; числа — из <see cref="AttemptFactsBuilderConfig"/>.
/// </summary>
/// <remarks>
/// <para>Оси: диктант, письмо по памяти и спринт зачисляют обе (<c>dictationAxes</c>), копирование и обводка — только исполнение
/// (<c>copyAxes</c>; образец был виден). Незачисляемая ось — <see cref="AxisOutcome.NotCredited"/>.</para>
/// <para>Исход (М §8.3): <c>wrong</c> — стоп-ошибка на зачисляемой оси или форма ниже порога больше чем на <c>slowBand</c>;
/// <c>slow</c> — иначе, если латентность цели выше порога, использована подсказка или форма чуть ниже порога; иначе <c>correct</c>.
/// Подсказка слова переносится и на составляющие: какая буква подсказана, оценщик не различает, поэтому продвигать составляющие нельзя.</para>
/// <para>Процессные стоп-ошибки (<c>P1</c>–<c>P3</c>, открытый вопрос В22; <c>P4</c> — замечание без понижения): всегда дают
/// <see cref="AttemptFacts.ProcessOk"/> = <c>false</c>. В мягком режиме (<c>processErrorsHard = false</c>) в исход и ось исполнения они
/// <b>не входят</b> — это предусловие <see cref="OutcomeClassifier"/>; в жёстком — ось исполнения провалена, исход <c>wrong</c>.</para>
/// <para>Низкая уверенность или нераспознанная попытка (<c>U0</c>): один факт явной карточки с исходом «не применимо», осями «не зачисляется»
/// и <see cref="Confidence.Low"/>; неявных фактов нет. «Не помню»: один факт явной карточки, неявных нет; <c>wrong</c> — только у
/// <see cref="CardKind.RecallMeaningWord"/> (М §14.4), остальные карточки не меняются. Бумага и пробная попытка: <c>MeasurementOnly</c> у всех фактов.</para>
/// <para>«Только готовые карточки» и «не чаще раза в день» здесь не применяются — это <see cref="Leitner.Apply"/>.</para>
/// </remarks>
public sealed class AttemptFactsBuilder
{
    /// <summary>Допуск при сравнении формы с порогом: 0,70 − 0,10 в двоичной дроби не равно 0,60.</summary>
    private const double FormEpsilon = 1e-9;

    private readonly AttemptFactsBuilderConfig _config;

    /// <summary>Создаёт сборщик.</summary>
    public AttemptFactsBuilder(AttemptFactsBuilderConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    /// <summary>Читает числа из снимка конфигурации.</summary>
    /// <exception cref="ConfigException">См. <see cref="AttemptFactsBuilderConfig.FromSnapshot"/>.</exception>
    public static AttemptFactsBuilder FromSnapshot(ConfigSnapshot snapshot) => new(AttemptFactsBuilderConfig.FromSnapshot(snapshot));

    /// <summary>Головная карточка элемента по префиксу <see cref="ItemId"/> (формат §3.5).</summary>
    /// <exception cref="ArgumentException">Префикс неизвестен: у такого элемента нет головной карточки.</exception>
    public static CardKind HeadCardFor(ItemId item)
    {
        string text = item.Value;
        int slash = text.IndexOf('/', StringComparison.Ordinal);
        return (slash < 0 ? text : text[..slash]) switch
        {
            "letter" => CardKind.WriteSoundCursive,
            "capital" => CardKind.WriteCapital,
            "join" => CardKind.WriteJoin,
            "digraph" => CardKind.WriteSoundDigraph,
            "word" => CardKind.WriteWord,
            _ => throw new ArgumentException($"Item '{text}' has no head card.", nameof(item)),
        };
    }

    /// <summary>Какие оси зачисляет письмо в данном режиме.</summary>
    public CreditedAxes AxesFor(AttemptMode mode) => mode is AttemptMode.Copy or AttemptMode.Trace ? _config.CopyAxes : _config.DictationAxes;

    /// <summary>Строит факты: первым идёт факт явной карточки, затем неявные (по порядку <see cref="AttemptEvaluationInput.Components"/>).</summary>
    /// <exception cref="ArgumentException">Цель оценки не совпадает с целью задания; форма без порога; элемент без головной карточки.</exception>
    public ImmutableArray<AttemptFacts> Build(AttemptContext context, AttemptEvaluationInput input)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(input);
        if (input.Target is null || input.Target.Item != context.Target)
        {
            throw new ArgumentException("The evaluated target differs from the task target.", nameof(input));
        }

        CardKind card = CardFor(context);
        bool measurementOnly = context.MeasurementOnly || input.OnPaper;

        if (input.GaveUp)
        {
            // Оценки написания нет: исход — только у карточки значения (М §14.4), оси не зачисляются.
            AttemptFacts gave = Skeleton(context, input, input.Target, card, measurementOnly, isTarget: true) with
            {
                Outcome = card == CardKind.RecallMeaningWord ? AttemptOutcome.Wrong : AttemptOutcome.NotApplicable,
                Selection = AxisOutcome.NotCredited,
                Execution = AxisOutcome.NotCredited,
                GaveUp = true,
            };
            return [gave];
        }

        if (!input.Recognized || input.Confidence == Confidence.Low)
        {
            return [Skeleton(context, input, input.Target, card, measurementOnly, isTarget: true) with
            {
                Outcome = AttemptOutcome.NotApplicable,
                Selection = AxisOutcome.NotCredited,
                Execution = AxisOutcome.NotCredited,
                Confidence = Confidence.Low,
                ProcessOk = null,
            }];
        }

        CreditedAxes axes = AxesFor(context.Mode);
        var facts = ImmutableArray.CreateBuilder<AttemptFacts>(1 + input.Components.Length);
        facts.Add(Evaluate(context, input, input.Target, card, axes, measurementOnly, isTarget: true));
        foreach (ElementEvaluation component in input.Components)
        {
            facts.Add(Evaluate(context, input, component, HeadCardFor(component.Item), axes, measurementOnly, isTarget: false));
        }

        return facts.MoveToImmutable();
    }

    private static CardKind CardFor(AttemptContext context)
    {
        CardKind head = HeadCardFor(context.Target);

        // Единственное упражнение, чья явная карточка не головная карточка элемента: E39 пишет слово по значению (ADR-027).
        // Вторую, неявную строку write:word для E39 добавит T1.44.
        return context.ExerciseCode == "E39" && head == CardKind.WriteWord ? CardKind.RecallMeaningWord : head;
    }

    private static AttemptFacts Skeleton(AttemptContext context, AttemptEvaluationInput input, ElementEvaluation element, CardKind card, bool measurementOnly, bool isTarget) => new()
    {
        Item = element.Item,
        Card = card,
        ExerciseCode = context.ExerciseCode,
        Level = context.Level,
        LocalDate = input.LocalDate,
        Outcome = AttemptOutcome.NotApplicable,
        Selection = AxisOutcome.NotCredited,
        Execution = AxisOutcome.NotCredited,
        Confidence = input.Confidence,
        LetterContext = element.LetterContext ?? (isTarget ? context.LetterContext : null),
        PreviousLetter = element.PreviousLetter,
        NextLetter = element.NextLetter,
        ChosenOption = isTarget ? context.ChosenOption : null,
        Implicit = !isTarget,
        MeasurementOnly = measurementOnly,
        LatencyMs = isTarget ? input.LatencyMs : null,
        DurationMs = isTarget ? input.DurationMs : null,
        HintUsed = input.HintUsed,
        Experiments = context.Experiments,
    };

    private AttemptFacts Evaluate(AttemptContext context, AttemptEvaluationInput input, ElementEvaluation element, CardKind card, CreditedAxes axes, bool measurementOnly, bool isTarget)
    {
        bool processStop = false;
        bool selectionStop = isTarget && context.ChoiceCorrect == false;
        bool executionStop = false;
        foreach (ErrorFinding finding in element.Findings)
        {
            if (!finding.IsStop)
            {
                continue;
            }

            if (IsProcessCode(finding.Code))
            {
                processStop = true;
            }
            else if (finding.Code == "P4")
            {
                // В22: лишний штрих — замечание, не стоп-ошибка процесса и не повод понижать.
            }
            else if (finding.Axis == FindingAxis.Selection)
            {
                selectionStop = true;
            }
            else if (finding.Axis == FindingAxis.Execution)
            {
                executionStop = true;
            }
        }

        // Мягкий режим: процессная ошибка в исход и ось исполнения не входит (предусловие OutcomeClassifier).
        executionStop |= processStop && _config.ProcessErrorsHard;

        bool formSlow = false;
        if (element.Form is { } form)
        {
            double threshold = _config.FormForCorrect[(int)(element.FormBand
                ?? throw new ArgumentException($"Element '{element.Item}' has a form score but no form band.", nameof(element)))];
            if (form < threshold - _config.SlowBand - FormEpsilon)
            {
                executionStop = true;
            }
            else if (form < threshold - FormEpsilon)
            {
                formSlow = true;
            }
        }

        AxisOutcome selection = axes.Selection ? (selectionStop ? AxisOutcome.Failed : AxisOutcome.Ok) : AxisOutcome.NotCredited;
        AxisOutcome execution = axes.Execution ? (executionStop ? AxisOutcome.Failed : AxisOutcome.Ok) : AxisOutcome.NotCredited;

        bool slowByLatency = isTarget && input.LatencyMs is { } latency && latency > LatencyLimit(card);
        AttemptOutcome outcome = selection == AxisOutcome.Failed || execution == AxisOutcome.Failed
            ? AttemptOutcome.Wrong
            : formSlow || slowByLatency || input.HintUsed ? AttemptOutcome.Slow : AttemptOutcome.Correct;

        return Skeleton(context, input, element, card, measurementOnly, isTarget) with
        {
            Outcome = outcome,
            Selection = selection,
            Execution = execution,
            ProcessOk = axes.Execution ? !processStop : null,
        };
    }

    private int LatencyLimit(CardKind card) => card is CardKind.WriteWord or CardKind.RecallMeaningWord ? _config.LatencyWordMs : _config.LatencyLetterMs;

    private static bool IsProcessCode(string code) => code is "P1" or "P2" or "P3";
}
