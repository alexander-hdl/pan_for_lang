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
/// <para>Явную карточку называет вызывающий (<see cref="AttemptEvaluationInput.Card"/>): сборщик её не угадывает и не подменяет.
/// Карточки составляющих — головные карточки их элементов (<see cref="HeadCardFor"/>).</para>
/// <para>Оси: диктант, письмо по памяти и спринт зачисляют обе (<c>dictationAxes</c>), копирование и обводка — только исполнение
/// (<c>copyAxes</c>; образец был виден). Незачисляемая ось — <see cref="AxisOutcome.NotCredited"/>. Стоп-ошибка на незачисляемой
/// оси не понижает карточку, но и не даёт продвижения: исход <see cref="AttemptOutcome.Slow"/>.</para>
/// <para>Исход (М §8.3): <c>wrong</c> — стоп-ошибка на зачисляемой оси или форма ниже порога больше чем на <c>slowBand</c>;
/// <c>slow</c> — иначе, если латентность цели выше порога, использована подсказка, форма чуть ниже порога, есть мягкая процессная ошибка
/// или стоп-ошибка на незачисляемой оси; иначе <c>correct</c>. Подсказка слова переносится и на составляющие: какая буква подсказана,
/// оценщик не различает, поэтому продвигать составляющие нельзя.</para>
/// <para>Процессные стоп-ошибки (<see cref="ErrorFinding.IsProcess"/> и <see cref="ErrorFinding.IsStop"/>) всегда дают
/// <see cref="AttemptFacts.ProcessOk"/> = <c>false</c>, ось исполнения не трогают. Мягкий режим (<c>processErrorsHard = false</c>): исход <c>slow</c>.
/// Жёсткий: исход <c>wrong</c> при верных осях — <see cref="OutcomeClassifier"/> даёт по такому факту понижение с причиной
/// <see cref="DecisionReason.ProcessHard"/>. Если процесс не оценивался, <c>ProcessOk = null</c>.</para>
/// <para>Низкая уверенность или нераспознанная попытка (<c>U0</c>): по одному факту на элемент с исходом «не применимо», осями «не зачисляется»
/// и <see cref="Confidence.Low"/>. «Не помню»: один факт явной карточки, неявных нет; <c>wrong</c> — только у
/// <see cref="CardKind.RecallMeaningWord"/> (М §14.4). Бумага, пробная попытка и диагностика: <c>MeasurementOnly</c> у всех фактов.</para>
/// <para>E39 (<see cref="CardKind.RecallMeaningWord"/>, М §14.4): исход значения — по <see cref="AttemptEvaluationInput.CorrectGraphemeShare"/> против
/// <c>learner.vocab.correctGraphemeShare</c> (<c>correct</c> / <c>slow</c> по латентности слова или подсказке / <c>wrong</c>), оси — <c>implicitCredit.meaningRecall.axes</c>.
/// Если значение не <c>wrong</c>, сборщик добавляет неявный факт карточки <see cref="CardKind.WriteWord"/> (<c>alsoCredits</c>) и факты составляющих, как у диктанта;
/// при <c>wrong</c> написание не оценивается — остаётся один факт.</para>
/// <para>Повторы: за попытку — один факт на пару «элемент + карточка»; побеждает худший исход, оси — худшие, результат не зависит от порядка.</para>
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

    /// <summary>Головная карточка элемента по префиксу <see cref="ItemId"/> (формат §3.5); нужна для составляющих слова.</summary>
    /// <exception cref="ArgumentException">Префикс неизвестен; фразы (<c>phrase/</c>) не поддержаны до решения по архитектуре.</exception>
    public static CardKind HeadCardFor(ItemId item)
    {
        string text = item.Value;
        int slash = text.IndexOf('/', StringComparison.Ordinal);
        string prefix = slash < 0 ? text : text[..slash];
        return prefix switch
        {
            "letter" => CardKind.WriteSoundCursive,
            "capital" => CardKind.WriteCapital,
            "join" => CardKind.WriteJoin,
            "digraph" => CardKind.WriteSoundDigraph,
            "word" => CardKind.WriteWord,
            "phrase" => throw new ArgumentException($"Item '{text}': phrases are not supported until the architecture decision on phrase cards.", nameof(item)),
            _ => throw new ArgumentException($"Item '{text}' has no head card.", nameof(item)),
        };
    }

    /// <summary>
    /// Какие оси зачисляет письмо в данном режиме.
    /// </summary>
    /// <remarks>
    /// Известное ограничение до решения методиста: спринт слов (E25) — копирование в режиме <see cref="AttemptMode.Sprint"/> — получает
    /// обе оси, хотя образец виден.
    /// </remarks>
    public CreditedAxes AxesFor(AttemptMode mode) => mode is AttemptMode.Copy or AttemptMode.Trace ? _config.CopyAxes : _config.DictationAxes;

    /// <summary>Строит факты: первым идёт факт явной карточки, затем неявные (по порядку первого вхождения в <see cref="AttemptEvaluationInput.Components"/>).</summary>
    /// <exception cref="ArgumentException">Цель оценки не совпадает с целью задания; форма без порога, с недопустимым порогом или <c>NaN</c>; элемент без головной карточки;
    /// карточка значения без <see cref="AttemptEvaluationInput.CorrectGraphemeShare"/> (кроме «Не помню» и нераспознанной попытки).</exception>
    public ImmutableArray<AttemptFacts> Build(AttemptContext context, AttemptEvaluationInput input)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(input);
        if (input.Target is null || input.Target.Item != context.Target)
        {
            throw new ArgumentException("The evaluated target differs from the task target.", nameof(input));
        }

        CardKind card = input.Card;
        bool measurementOnly = context.MeasurementOnly || input.OnPaper || context.Mode == AttemptMode.Diagnostic;

        if (input.GaveUp)
        {
            // Оценки написания нет: исход — только у карточки значения (М §14.4), оси не зачисляются.
            AttemptFacts gave = Skeleton(context, input, input.Target, card, measurementOnly, isTarget: true) with
            {
                Outcome = card == CardKind.RecallMeaningWord ? AttemptOutcome.Wrong : AttemptOutcome.NotApplicable,
                GaveUp = true,
            };
            return [gave];
        }

        var facts = new List<AttemptFacts>(1 + input.Components.Length);
        if (!input.Recognized || input.Confidence == Confidence.Low)
        {
            facts.Add(Skeleton(context, input, input.Target, card, measurementOnly, isTarget: true) with { Confidence = Confidence.Low });
            foreach (ElementEvaluation component in input.Components)
            {
                facts.Add(Skeleton(context, input, component, HeadCardFor(component.Item), measurementOnly, isTarget: false) with { Confidence = Confidence.Low });
            }

            return Fold(facts);
        }

        CreditedAxes axes = AxesFor(context.Mode);
        if (card == CardKind.RecallMeaningWord)
        {
            // E39 (М §14.4): исход значения — по доле верных графем; при «неверно» написание не оценивается.
            AttemptFacts meaning = MeaningFact(context, input, measurementOnly);
            facts.Add(meaning);
            if (meaning.Outcome == AttemptOutcome.Wrong)
            {
                return [meaning];
            }

            // Верное значение зачисляет и карточку написания слова — тем же механизмом неявного зачисления, что у диктанта.
            facts.Add(Evaluate(context, input, input.Target, CardKind.WriteWord, axes, measurementOnly, isTarget: true) with { Implicit = true });
        }
        else
        {
            facts.Add(Evaluate(context, input, input.Target, card, axes, measurementOnly, isTarget: true));
        }

        foreach (ElementEvaluation component in input.Components)
        {
            facts.Add(Evaluate(context, input, component, HeadCardFor(component.Item), axes, measurementOnly, isTarget: false));
        }

        return Fold(facts);
    }

    /// <summary>Сворачивает повторы: один факт на пару «элемент + карточка»; порядок — по первому вхождению.</summary>
    private static ImmutableArray<AttemptFacts> Fold(List<AttemptFacts> facts)
    {
        var result = new List<AttemptFacts>(facts.Count);
        foreach (AttemptFacts fact in facts)
        {
            int index = result.FindIndex(r => r.Item == fact.Item && r.Card == fact.Card);
            if (index < 0)
            {
                result.Add(fact);
            }
            else
            {
                result[index] = Merge(result[index], fact);
            }
        }

        return [.. result];
    }

    private static AttemptFacts Merge(AttemptFacts a, AttemptFacts b)
    {
        AttemptFacts worse = OutcomeRank(b.Outcome) > OutcomeRank(a.Outcome) ? b : a;
        return worse with
        {
            Selection = FromRank(Math.Max(AxisRank(a.Selection), AxisRank(b.Selection))),
            Execution = FromRank(Math.Max(AxisRank(a.Execution), AxisRank(b.Execution))),
            ProcessOk = a.ProcessOk == false || b.ProcessOk == false ? false : a.ProcessOk is null || b.ProcessOk is null ? null : true,
            Implicit = a.Implicit && b.Implicit,
            HintUsed = a.HintUsed || b.HintUsed,
            LatencyMs = a.LatencyMs ?? b.LatencyMs,
            DurationMs = a.DurationMs ?? b.DurationMs,
        };
    }

    private static int OutcomeRank(AttemptOutcome outcome) => outcome switch
    {
        AttemptOutcome.Wrong => 3,
        AttemptOutcome.Slow => 2,
        AttemptOutcome.Correct => 1,
        _ => 0,
    };

    private static int AxisRank(AxisOutcome axis) => axis switch
    {
        AxisOutcome.Failed => 2,
        AxisOutcome.Ok => 1,
        _ => 0,
    };

    private static AxisOutcome FromRank(int rank) => rank switch
    {
        2 => AxisOutcome.Failed,
        1 => AxisOutcome.Ok,
        _ => AxisOutcome.NotCredited,
    };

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

            if (finding.IsProcess)
            {
                processStop = true;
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

        // Процесс письма оценивается только вместе с исполнением.
        processStop &= axes.Execution;

        bool formSlow = false;
        if (element.Form is { } form)
        {
            if (element.FormBand is not { } band || !Enum.IsDefined(band))
            {
                throw new ArgumentException($"Element '{element.Item}' has a form score but no valid form band.", nameof(element));
            }

            if (double.IsNaN(form))
            {
                throw new ArgumentException($"Element '{element.Item}' has a NaN form score.", nameof(element));
            }

            double threshold = _config.FormForCorrect[(int)band];
            if (form < threshold - _config.SlowBand - FormEpsilon)
            {
                executionStop = true;
            }
            else if (form < threshold - FormEpsilon)
            {
                formSlow = true;
            }
        }

        // Стоп-ошибка на незачисляемой оси: не понижает, но и не продвигает.
        bool blocked = (selectionStop && !axes.Selection) || (executionStop && !axes.Execution);

        AxisOutcome selection = axes.Selection ? (selectionStop ? AxisOutcome.Failed : AxisOutcome.Ok) : AxisOutcome.NotCredited;
        AxisOutcome execution = axes.Execution ? (executionStop ? AxisOutcome.Failed : AxisOutcome.Ok) : AxisOutcome.NotCredited;

        bool slowByLatency = isTarget && input.LatencyMs is { } latency && latency > LatencyLimit(card);
        AttemptOutcome outcome;
        if (selection == AxisOutcome.Failed || execution == AxisOutcome.Failed || (processStop && _config.ProcessErrorsHard))
        {
            outcome = AttemptOutcome.Wrong;
        }
        else
        {
            outcome = formSlow || slowByLatency || input.HintUsed || blocked || processStop ? AttemptOutcome.Slow : AttemptOutcome.Correct;
        }

        return Skeleton(context, input, element, card, measurementOnly, isTarget) with
        {
            Outcome = outcome,
            Selection = selection,
            Execution = execution,
            ProcessOk = processStop ? false : axes.Execution && element.ProcessAssessed ? true : null,
        };
    }

    /// <summary>Факт карточки значения (E39): доля верных графем против порога; медленно — по латентности слова или подсказке (первые буквы).</summary>
    private AttemptFacts MeaningFact(AttemptContext context, AttemptEvaluationInput input, bool measurementOnly)
    {
        if (input.CorrectGraphemeShare is not { } share || double.IsNaN(share) || share < 0 || share > 1)
        {
            throw new ArgumentException("The meaning card needs a correct-grapheme share in 0..1.", nameof(input));
        }

        AttemptOutcome outcome;
        if (share < _config.CorrectGraphemeShare - FormEpsilon)
        {
            outcome = AttemptOutcome.Wrong;
        }
        else
        {
            bool slow = input.HintUsed || (input.LatencyMs is { } latency && latency > LatencyLimit(CardKind.RecallMeaningWord));
            outcome = slow ? AttemptOutcome.Slow : AttemptOutcome.Correct;
        }

        AxisOutcome Axis(bool credited) => !credited ? AxisOutcome.NotCredited : outcome == AttemptOutcome.Wrong ? AxisOutcome.Failed : AxisOutcome.Ok;
        return Skeleton(context, input, input.Target, CardKind.RecallMeaningWord, measurementOnly, isTarget: true) with
        {
            Outcome = outcome,
            Selection = Axis(_config.MeaningAxes.Selection),
            Execution = Axis(_config.MeaningAxes.Execution),
        };
    }

    private int LatencyLimit(CardKind card) =>
        card is CardKind.WriteWord or CardKind.RecallMeaningWord or CardKind.ReadWord or CardKind.WritePhrase or CardKind.ListenWordPicture
            ? _config.LatencyWordMs
            : _config.LatencyLetterMs;
}
