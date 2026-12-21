using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Вход правила статуса буквы или диграфа (М §8.2).</summary>
/// <param name="Current">Текущий статус элемента.</param>
/// <param name="Attempts">Последние попытки элемента от старых к новым (<see cref="StatusAttempt.Id"/> строго возрастает; по М §8.1 хранится 20).</param>
/// <param name="DemoShown">Показана демонстрация.</param>
/// <param name="CopyDone">Выполнена хотя бы одна копия (само «хотя бы 1» в конфигурации не вынесено; число копий считает вызывающий).</param>
/// <param name="HeadBox">Коробка головной карточки (М §8.3).</param>
/// <param name="DistinctContexts">Сколько разных контекстов (соседи и позиции) буква верно написана (<c>item_state.contexts</c>).</param>
/// <param name="HistoryCutoffId">Граница истории после последнего понижения (<see cref="StatusDecision.HistoryCutoffId"/>).</param>
public sealed record LetterStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool DemoShown,
    bool CopyDone,
    int HeadBox,
    int DistinctContexts,
    long? HistoryCutoffId = null);

/// <summary>Вход правила статуса заглавной (М §8.2, «сниженный критерий»).</summary>
/// <param name="Current">Текущий статус; выше «освоена» не бывает.</param>
/// <param name="Attempts">Последние попытки от старых к новым.</param>
/// <param name="DemoShown">Показана демонстрация.</param>
/// <param name="CopyDone">Выполнена хотя бы одна копия.</param>
/// <param name="HistoryCutoffId">Граница истории после понижения.</param>
public sealed record CapitalStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool DemoShown,
    bool CopyDone,
    long? HistoryCutoffId = null);

/// <summary>Вход правила статуса соединения-семейства (М §8.2).</summary>
/// <param name="Current">Текущий статус; выше «освоена» не бывает.</param>
/// <param name="Attempts">Попытки по экземплярам семейства (<see cref="StatusAttempt.Pair"/> — пара) от старых к новым.</param>
/// <param name="DemoShown">Показана демонстрация.</param>
/// <param name="CopyDone">Выполнена хотя бы одна копия.</param>
/// <param name="IsJf9">Семейство JF9 (пар мало: действуют сниженные числа).</param>
/// <param name="HistoryCutoffId">Граница истории после понижения.</param>
public sealed record JoinStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool DemoShown,
    bool CopyDone,
    bool IsJf9,
    long? HistoryCutoffId = null);

/// <summary>Вход правила статуса слова (М §8.2, §14.1).</summary>
/// <param name="Current">Текущий статус: Закрыта, Изучается или Освоена.</param>
/// <param name="Attempts">Попытки по слову от старых к новым; диктанты — <see cref="AttemptMode.Dictation"/>.</param>
/// <param name="Active">Слово активно (в активном наборе).</param>
/// <param name="MeaningBox">Коробка карточки значения; <see langword="null"/> — карточки нет (слово вне трека словаря).</param>
public sealed record WordStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool Active,
    int? MeaningBox);

/// <summary>
/// Правила статусов мастерства (М §8.2): чистые функции «состояние + история попыток → решение».
/// Только пороги из <see cref="StatusConfig"/>, даты — из попыток, ни времени, ни хранения.
/// <para>
/// <b>Общее.</b> Повышение пересчитывается по истории и может перешагнуть несколько ступеней; результат не ниже входного статуса
/// (критерии входа не проверяются как условия удержания). Понижение — не больше одного правила за вызов, повышения в том же вызове нет.
/// Попытки с <see cref="Confidence.Low"/> и пробные (<see cref="StatusAttempt.MeasurementOnly"/>) не учитываются ни для повышения, ни для понижения
/// (М §4.1, R11; ARCHITECTURE.md В21); обводка и диагностика не засчитываются как «по памяти».
/// </para>
/// <para>
/// <b>Коробки.</b> Правила статусов коробок Leitner <b>не трогают</b>: коробка уже изменена <see cref="Leitner"/> по исходу <c>wrong</c>.
/// Они читают <c>HeadBox</c> для «устойчива». Подъём опоры на ступень при понижении (М §8.2) — T1.21, возврат в цикл исправления — T1.22:
/// решение лишь сообщает о понижении через <see cref="StatusDecision.Reason"/>.
/// </para>
/// </summary>
public sealed class StatusRules
{
    private const double Epsilon = 1e-9;
    private readonly StatusConfig _cfg;

    /// <summary>Создаёт правила на числах конфигурации.</summary>
    public StatusRules(StatusConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _cfg = config;
    }

    /// <summary>
    /// Буква (строчная). Ступени: «изучается» — демонстрация и копия; «знакома» — верно по памяти (L1/L0);
    /// «освоена» — ≥ N верных по памяти с формой не ниже порога в ≥ 2 днях, среди них диктант слова;
    /// «устойчива» — коробка ≥ 4, верный L0 после интервала ≥ 7 дней, последние 10 попыток без стоп-ошибок и межалфавитных подстановок, ≥ 3 контекстов;
    /// «автоматизирована» — ≥ 2 спринтов подряд с верным процессом и формой не ниже порога.
    /// Понижения: «устойчива»/«автоматизирована» → «освоена» (стоп-ошибка на L0 или ошибка процесса в спринте);
    /// «освоена» → «знакома» (стоп-ошибки подряд в одной сессии).
    /// </summary>
    /// <exception cref="ArgumentException">Попытки не упорядочены по <see cref="StatusAttempt.Id"/>.</exception>
    public StatusDecision EvaluateLetter(LetterStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return EvaluateLadder(input.Current, MasteryStatus.Automated, input.Attempts, input.HistoryCutoffId, (counted, fresh) =>
        {
            if (!input.DemoShown || !input.CopyDone)
            {
                return MasteryStatus.Locked;
            }

            return LetterAchieved(counted, fresh, input.HeadBox, input.DistinctContexts);
        });
    }

    /// <summary>
    /// Диграф: в М §8.2 отдельного критерия нет, головная карточка <c>write:sound&gt;digraph</c> — как у буквы;
    /// применяется лестница буквы с теми же числами (см. отчёт T1.20, вопрос о диграфе).
    /// </summary>
    public StatusDecision EvaluateDigraph(LetterStatusInput input) => EvaluateLetter(input);

    /// <summary>
    /// Заглавная: «освоена» по сниженному критерию — ≥ 2 верных в изоляции (L1/L0) в ≥ 2 днях; ≥ 2 верных применения в начале фразы;
    /// процесс верен не реже заданной доли последних попыток; форма верных попыток не ниже порога.
    /// «Устойчива» и «автоматизирована» не требуются: выше «освоена» не поднимается.
    /// Понижение «освоена» → «знакома» — как у буквы.
    /// </summary>
    public StatusDecision EvaluateCapital(CapitalStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return EvaluateLadder(input.Current, MasteryStatus.Mastered, input.Attempts, input.HistoryCutoffId, (counted, fresh) =>
        {
            if (!input.DemoShown || !input.CopyDone)
            {
                return MasteryStatus.Locked;
            }

            var memory = fresh.Where(FromMemoryCorrect).ToList();
            if (memory.Count < _cfg.FamiliarCorrect)
            {
                return MasteryStatus.Learning;
            }

            var good = fresh.Where(a => FromMemoryCorrect(a) && FormAtLeast(a, _cfg.CapitalMinForm)).ToList();
            int isolated = good.Count(a => a.Context == LetterContext.Isolated);
            int isolatedDays = good.Where(a => a.Context == LetterContext.Isolated).Select(a => a.Date).Distinct().Count();
            int phrase = fresh.Count(a => a.PhraseStart && a.Outcome == AttemptOutcome.Correct && FormAtLeast(a, _cfg.CapitalMinForm));
            var window = counted.Where(a => a.ProcessOk.HasValue || a.ProcessError).TakeLast(_cfg.CapitalProcessWindow).ToList();
            bool processOk = window.Count > 0 && window.Count(a => !a.ProcessError) >= _cfg.CapitalProcessShare * window.Count - Epsilon;

            bool mastered = isolated >= _cfg.CapitalIsolatedCorrect && isolatedDays >= _cfg.CapitalDistinctDays
                && phrase >= _cfg.CapitalPhraseStartUses && processOk;
            return mastered ? MasteryStatus.Mastered : MasteryStatus.Familiar;
        });
    }

    /// <summary>
    /// Соединение (семейство): «освоено» — ≥ 5 верных экземпляров в ≥ 3 разных парах и ≥ 2 днях (JF9: ≥ 3 экземпляров в ≥ 2 парах).
    /// «Верный экземпляр» — исход <c>correct</c> по соединению (отрыв, вход, высота и угол уже учтены оценщиком); обводка и диагностика не считаются.
    /// «Изучается»/«знакома» — как у буквы; выше «освоена» не поднимается; понижение «освоена» → «знакома» — как у буквы.
    /// </summary>
    public StatusDecision EvaluateJoin(JoinStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return EvaluateLadder(input.Current, MasteryStatus.Mastered, input.Attempts, input.HistoryCutoffId, (counted, fresh) =>
        {
            if (!input.DemoShown || !input.CopyDone)
            {
                return MasteryStatus.Locked;
            }

            var instances = fresh.Where(a => a.Outcome == AttemptOutcome.Correct && a.Mode is not (AttemptMode.Trace or AttemptMode.Diagnostic)).ToList();
            int need = input.IsJf9 ? _cfg.Jf9CorrectInstances : _cfg.JoinCorrectInstances;
            int needPairs = input.IsJf9 ? _cfg.Jf9DistinctPairs : _cfg.JoinDistinctPairs;
            int pairs = instances.Where(a => a.Pair is not null).Select(a => a.Pair).Distinct().Count();
            int days = instances.Select(a => a.Date).Distinct().Count();
            if (instances.Count >= need && pairs >= needPairs && days >= _cfg.JoinDistinctDays)
            {
                return MasteryStatus.Mastered;
            }

            return fresh.Any(FromMemoryCorrect) ? MasteryStatus.Familiar : MasteryStatus.Learning;
        });
    }

    /// <summary>
    /// Слово: «изучается» — слово активно; «освоено по написанию» — ≥ 2 верных диктанта (все графемы верны, нет стоп-ошибок,
    /// лишних отрывов не больше допустимого) в ≥ 2 разных днях. Критерий по значению отдельный: карточка значения в коробке ≥ <c>meaningBox</c> —
    /// он отдаётся флагом <see cref="WordStatusDecision.MeaningMastered"/> и на статус по написанию не влияет (М §8.2, §14.1).
    /// Понижений у слова в М §8.2 нет: «освоено» остаётся (слово уходит в пул, а забывание ловит карточка).
    /// </summary>
    public WordStatusDecision EvaluateWord(WordStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Current is not (MasteryStatus.Locked or MasteryStatus.Learning or MasteryStatus.Mastered))
        {
            throw new ArgumentException($"A word has no status {input.Current}.", nameof(input));
        }

        var counted = Counted(input.Attempts);
        var dictations = counted.Where(a => a.Mode == AttemptMode.Dictation && a.AllGraphemesCorrect
            && a.Stop == StopErrorKind.None && a.ExtraLifts <= _cfg.WordExtraLiftsAllowed).ToList();
        bool spelled = dictations.Count >= _cfg.WordCorrectDictations
            && dictations.Select(a => a.Date).Distinct().Count() >= _cfg.WordDistinctDays;
        var computed = spelled ? MasteryStatus.Mastered : input.Active ? MasteryStatus.Learning : MasteryStatus.Locked;
        var result = input.Current > computed ? input.Current : computed;
        bool meaning = input.MeaningBox is { } box && box >= _cfg.WordMeaningBox;
        return new WordStatusDecision(result, input.Current, result > input.Current ? StatusReason.Promoted : StatusReason.Unchanged, meaning);
    }

    private MasteryStatus LetterAchieved(IReadOnlyList<StatusAttempt> counted, IReadOnlyList<StatusAttempt> fresh, int headBox, int contexts)
    {
        var memory = fresh.Where(FromMemoryCorrect).ToList();
        if (memory.Count < _cfg.FamiliarCorrect)
        {
            return MasteryStatus.Learning;
        }

        var good = memory.Where(a => FormAtLeast(a, _cfg.MasteredMinForm)).ToList();
        bool mastered = good.Count >= _cfg.MasteredCorrect
            && good.Select(a => a.Date).Distinct().Count() >= _cfg.MasteredDistinctDays
            && (!_cfg.MasteredRequiresDictation || good.Any(a => a.Mode == AttemptMode.Dictation));
        if (!mastered)
        {
            return MasteryStatus.Familiar;
        }

        bool stable = headBox >= _cfg.StableHeadMinBox
            && contexts >= _cfg.StableMinContexts
            && counted.TakeLast(_cfg.StableCleanLastN).All(a => a.Stop == StopErrorKind.None && !a.CrossAlphabetSubstitution)
            && HasL0AfterInterval(counted, fresh);
        if (!stable)
        {
            return MasteryStatus.Mastered;
        }

        var sprints = fresh.Where(a => a.Mode == AttemptMode.Sprint).TakeLast(_cfg.AutomatedSprintsInRow).ToList();
        bool automated = sprints.Count == _cfg.AutomatedSprintsInRow
            && sprints.All(a => a.ProcessOk == true && a.Stop == StopErrorKind.None && FormAtLeast(a, _cfg.AutomatedMinForm));
        return automated ? MasteryStatus.Automated : MasteryStatus.Stable;
    }

    // Верная попытка на L0 (после границы истории), предыдущая попытка элемента — не менее чем за N дней до неё.
    private bool HasL0AfterInterval(IReadOnlyList<StatusAttempt> counted, IReadOnlyList<StatusAttempt> fresh)
    {
        var freshIds = fresh.Select(a => a.Id).ToHashSet();
        for (int i = 1; i < counted.Count; i++)
        {
            var a = counted[i];
            if (freshIds.Contains(a.Id) && a.Level == SupportLevel.L0 && FromMemoryCorrect(a)
                && a.Date.DayNumber - counted[i - 1].Date.DayNumber >= _cfg.StableMinIntervalDays)
            {
                return true;
            }
        }

        return false;
    }

    private StatusDecision EvaluateLadder(
        MasteryStatus current,
        MasteryStatus max,
        IReadOnlyList<StatusAttempt> attempts,
        long? cutoff,
        Func<IReadOnlyList<StatusAttempt>, IReadOnlyList<StatusAttempt>, MasteryStatus> achieved)
    {
        if (current > max)
        {
            throw new ArgumentException($"Status {current} is not reachable for this kind of element.", nameof(current));
        }

        var counted = Counted(attempts);
        var fresh = cutoff is { } c ? counted.Where(a => a.Id > c).ToList() : counted;

        if (counted.Count > 0 && counted[^1] is var last && fresh.Count > 0 && fresh[^1].Id == last.Id)
        {
            if (current >= MasteryStatus.Stable)
            {
                if (last.Level == SupportLevel.L0 && IsDemotingStop(last))
                {
                    return new StatusDecision(MasteryStatus.Mastered, current, StatusReason.DemotedStopErrorOnL0, last.Id);
                }

                if (last.Mode == AttemptMode.Sprint && last.ProcessError && _cfg.ProcessErrorsHard)
                {
                    return new StatusDecision(MasteryStatus.Mastered, current, StatusReason.DemotedProcessErrorInSprint, last.Id);
                }
            }

            if (current == MasteryStatus.Mastered && InARow(counted, _cfg.DemoteStopErrorsInRow))
            {
                return new StatusDecision(MasteryStatus.Familiar, current, StatusReason.DemotedStopErrorsInRow, last.Id);
            }
        }

        var computed = achieved(counted, fresh);
        var result = current > computed ? current : computed;
        return new StatusDecision(result, current, result > current ? StatusReason.Promoted : StatusReason.Unchanged, cutoff);
    }

    // Последние n учтённых попыток — стоп-ошибки, все в одной сессии (М §8.2).
    private bool InARow(List<StatusAttempt> counted, int n)
    {
        if (counted.Count < n)
        {
            return false;
        }

        var tail = counted.Skip(counted.Count - n).ToList();
        return tail.All(IsDemotingStop) && tail.All(a => a.Session == tail[0].Session);
    }

    // Процессная стоп-ошибка понижает, только когда точность оценщика подтверждена (FR-7: processErrorsHard).
    private bool IsDemotingStop(StatusAttempt a) =>
        a.Stop == StopErrorKind.Other || (a.Stop == StopErrorKind.Process && _cfg.ProcessErrorsHard);

    private static bool FromMemoryCorrect(StatusAttempt a) =>
        a.Outcome == AttemptOutcome.Correct
        && a.Level is SupportLevel.L1 or SupportLevel.L0
        && a.Mode is AttemptMode.Memory or AttemptMode.Dictation or AttemptMode.Sprint;

    private static bool FormAtLeast(StatusAttempt a, double min) => a.Form is { } f && f >= min - Epsilon;

    private static List<StatusAttempt> Counted(IReadOnlyList<StatusAttempt> attempts)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        for (int i = 1; i < attempts.Count; i++)
        {
            if (attempts[i].Id <= attempts[i - 1].Id)
            {
                throw new ArgumentException("Attempts must be ordered by strictly increasing Id.", nameof(attempts));
            }
        }

        return attempts.Where(a => !a.MeasurementOnly && a.Confidence != Confidence.Low).ToList();
    }
}
