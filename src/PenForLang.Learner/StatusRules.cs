using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Вход правила статуса буквы или диграфа (М §8.2).</summary>
/// <param name="Current">Текущий статус элемента (<c>item_state.status</c>).</param>
/// <param name="Attempts">Попытки элемента от старых к новым (<see cref="StatusAttempt.Id"/> строго возрастает; по М §8.1 хранится 20). Вызывающий берёт их из <c>attempts[]</c>.</param>
/// <param name="DemoShown">Показана демонстрация (вызывающий берёт из журнала цикла §4.2).</param>
/// <param name="CopyDone">Выполнена хотя бы одна копия (само «хотя бы 1» в конфигурации не вынесено; число копий считает вызывающий).</param>
/// <param name="HeadBox">Текущая коробка головной карточки (<c>card_state.box</c>; М §8.3). Читается как есть, на всё пакетное применение.</param>
/// <param name="DistinctContexts">Сколько разных контекстов (соседи и позиции) буква верно написана (<c>item_state.contexts_json</c>).</param>
/// <param name="HistoryCutoffId">Граница истории после последнего понижения (<see cref="StatusDecision.HistoryCutoffId"/>, хранится вместе со статусом).</param>
/// <param name="HistoryComplete">
/// Вызывающий подтверждает, что в <paramref name="Attempts"/> переданы все попытки элемента после <paramref name="LastProcessedAttemptId"/>.
/// Зачем: история — окно последних попыток (М §8.1: хранится 20), и если окно «ушло вперёд» дальше необработанных попыток, правила
/// не увидят пропущенные попытки (стоп-ошибку, верную попытку) и молча дадут неверный статус; узнать о пропуске по самим данным они не могут,
/// поэтому при <see langword="false"/> и разрыве в нумерации (самая ранняя переданная попытка имеет <see cref="StatusAttempt.Id"/> больше
/// <c>LastProcessedAttemptId + 1</c>) вход отклоняется <see cref="ArgumentException"/>.
/// </param>
/// <param name="LastProcessedAttemptId">
/// Последняя уже обработанная попытка (<see cref="StatusDecision.LastProcessedAttemptId"/>). <see langword="null"/> допустим только у нового элемента
/// (статус «закрыта» или «изучается»): иначе вся история переиграется заново, поэтому при статусе выше «изучается» это <see cref="ArgumentException"/>.
/// </param>
/// <param name="StableSinceAttemptId">
/// Попытка, на которой буква стала «устойчива» (<see cref="StatusDecision.StableSinceAttemptId"/>). <see langword="null"/> допустим только
/// при статусе ниже «устойчива»; при «устойчива» и выше — <see cref="ArgumentException"/>.
/// </param>
public sealed record LetterStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool DemoShown,
    bool CopyDone,
    int HeadBox,
    int DistinctContexts,
    bool HistoryComplete,
    long? HistoryCutoffId = null,
    long? LastProcessedAttemptId = null,
    long? StableSinceAttemptId = null);

/// <summary>Вход правила статуса заглавной (М §8.2, «сниженный критерий»).</summary>
/// <param name="Current">Текущий статус; выше «освоена» не бывает.</param>
/// <param name="Attempts">Попытки от старых к новым.</param>
/// <param name="DemoShown">Показана демонстрация.</param>
/// <param name="CopyDone">Выполнена хотя бы одна копия.</param>
/// <param name="HistoryComplete">Переданы все попытки после <paramref name="LastProcessedAttemptId"/> (см. <see cref="LetterStatusInput.HistoryComplete"/>).</param>
/// <param name="HistoryCutoffId">Граница истории после понижения.</param>
/// <param name="LastProcessedAttemptId">Последняя уже обработанная попытка; <see langword="null"/> допустим только у нового элемента (статус не выше «изучается»).</param>
public sealed record CapitalStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool DemoShown,
    bool CopyDone,
    bool HistoryComplete,
    long? HistoryCutoffId = null,
    long? LastProcessedAttemptId = null);

/// <summary>Вход правила статуса соединения-семейства (М §8.2).</summary>
/// <param name="Current">Текущий статус; выше «освоена» не бывает.</param>
/// <param name="Attempts">Попытки по экземплярам семейства (<see cref="StatusAttempt.Pair"/> — пара) от старых к новым.</param>
/// <param name="DemoShown">Показана демонстрация.</param>
/// <param name="CopyDone">Выполнена хотя бы одна копия.</param>
/// <param name="IsJf9">Семейство JF9 (пар мало: действуют сниженные числа; вызывающий берёт из идентификатора элемента).</param>
/// <param name="HistoryComplete">Переданы все попытки после <paramref name="LastProcessedAttemptId"/> (см. <see cref="LetterStatusInput.HistoryComplete"/>).</param>
/// <param name="HistoryCutoffId">Граница истории после понижения.</param>
/// <param name="LastProcessedAttemptId">Последняя уже обработанная попытка; <see langword="null"/> допустим только у нового элемента (статус не выше «изучается»).</param>
public sealed record JoinStatusInput(
    MasteryStatus Current,
    IReadOnlyList<StatusAttempt> Attempts,
    bool DemoShown,
    bool CopyDone,
    bool IsJf9,
    bool HistoryComplete,
    long? HistoryCutoffId = null,
    long? LastProcessedAttemptId = null);

/// <summary>Вход правила статуса слова (М §8.2, §14.1).</summary>
/// <param name="Current">Текущий статус: Закрыта, Изучается или Освоена.</param>
/// <param name="Attempts">Попытки по слову от старых к новым; диктанты — <see cref="AttemptMode.Dictation"/>.</param>
/// <param name="Active">Слово активно (<c>card_state.word_pool = active</c>).</param>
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
/// <b>Пакет попыток.</b> Правила обрабатывают все попытки с <see cref="StatusAttempt.Id"/> больше <c>LastProcessedAttemptId</c> по порядку —
/// так, как если бы их вызывали после каждой попытки. Каждая попытка даёт не больше одного шага: либо понижение, либо повышение на одну ступень.
/// Переход «закрыта» → «изучается» (демонстрация и копия) шага не тратит.
/// Все переходы пакета по порядку возвращает <see cref="StatusDecision.Transitions"/>: понижение внутри пакета, за которым идёт повышение, видно там,
/// даже если итоговый статус не изменился.
/// </para>
/// <para>
/// <b>Каскад.</b> Если текущий статус не ниже N, критерий ступени N считается выполненным и по окну попыток заново не проверяется;
/// проверяется только ступень выше текущей и только по попыткам после границы истории. Поэтому повышенный элемент не теряет статус
/// из-за того, что старые попытки вышли из окна, а понижение само по себе ничего не «пересчитывает».
/// Исключения: окно «последние N попыток без стоп-ошибок и подстановок» для «устойчива» берёт <b>всю</b> учтённую историю (и до границы),
/// а не только попытки после неё, и неполное окно (учтённых попыток меньше N) критерий не выполняет; окно процесса заглавной
/// (<c>status.capital.processWindow</c>) тоже берёт попытки и до границы истории. Поэтому после стоп-ошибки буква остаётся «освоена», пока после ошибки
/// не наберётся N чистых попыток.
/// </para>
/// <para>
/// <b>Прочее.</b> Попытки с <see cref="Confidence.Low"/> и пробные (<see cref="StatusAttempt.MeasurementOnly"/>) не учитываются ни для повышения,
/// ни для понижения (М §4.1, R11; ARCHITECTURE.md В21). «По памяти» — верно на L1/L0 в режиме памяти, диктанта или спринта.
/// «Разные дни» — разные <see cref="StatusAttempt.Date"/>, даже если занятие одно (через полночь).
/// </para>
/// <para>
/// <b>Коробки.</b> Правила статусов коробок Leitner <b>не трогают</b>: коробка уже изменена <see cref="Leitner"/> по исходу <c>wrong</c>.
/// Они читают <c>HeadBox</c> для «устойчива». Подъём опоры при понижении (М §8.2) — T1.21, цикл исправления — T1.22:
/// решение лишь сообщает о понижении через <see cref="StatusDecision.Reason"/>.
/// </para>
/// <para>
/// <b>Две стоп-ошибки подряд.</b> У «устойчивой» буквы стоп-ошибка на L0 понижает до «освоена» и ставит границу истории; вторая стоп-ошибка
/// в той же сессии, пока буква «освоена», даёт понижение до «знакома» — то есть две стоп-ошибки подряд в одной сессии проводят «устойчивую» букву
/// до «знакома» за два шага. Решение оркестратора, вопрос методисту открыт (М §8.2 это не оговаривает).
/// </para>
/// <para>
/// <b>Спринт.</b> Спринт с исходом <see cref="AttemptOutcome.Wrong"/> для «автоматизирована» не засчитывается, даже если процесс верен
/// и стоп-ошибки нет. Решение оркестратора, вопрос методисту открыт.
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
    /// «освоена» — ≥ N верных по памяти с формой не ниже порога в ≥ 2 днях, среди них диктант слова
    /// (режим диктанта и контекст «первая буква слова» или «внутри слова»; изолированная буква в диктанте не в счёт);
    /// «устойчива» — коробка ≥ 4, верная по памяти попытка на L0 с интервалом повторения головной карточки ≥ 7 дней
    /// (<see cref="StatusAttempt.HeadReviewIntervalDays"/>), последние 10 попыток (после границы истории) без стоп-ошибок и межалфавитных подстановок, ≥ 3 контекстов;
    /// «автоматизирована» — спринты ≥ 2 разных занятий подряд после входа в «устойчива» с верным процессом и формой не ниже порога.
    /// Понижения: «устойчива»/«автоматизирована» → «освоена» (стоп-ошибка на L0 или ошибка процесса в спринте);
    /// «освоена» → «знакома» (стоп-ошибки подряд в одной сессии).
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Попытки не упорядочены по <see cref="StatusAttempt.Id"/>; статус недостижим для вида; <c>LastProcessedAttemptId</c> не задан при статусе выше «изучается»;
    /// <c>StableSinceAttemptId</c> не задан при статусе «устойчива» и выше; в истории есть разрыв, а <see cref="LetterStatusInput.HistoryComplete"/> — <see langword="false"/>.
    /// </exception>
    public StatusDecision EvaluateLetter(LetterStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Current >= MasteryStatus.Stable && input.StableSinceAttemptId is null)
        {
            throw new ArgumentException($"StableSinceAttemptId is required for status {input.Current}.", nameof(input));
        }

        return RunLadder(
            input.Current,
            MasteryStatus.Automated,
            input.Attempts,
            input.LastProcessedAttemptId,
            input.HistoryComplete,
            input.HistoryCutoffId,
            input.StableSinceAttemptId,
            input.DemoShown && input.CopyDone,
            (next, ctx) => next switch
            {
                MasteryStatus.Familiar => FamiliarMet(ctx),
                MasteryStatus.Mastered => LetterMasteredMet(ctx),
                MasteryStatus.Stable => StableMet(ctx, input.HeadBox, input.DistinctContexts),
                MasteryStatus.Automated => AutomatedMet(ctx),
                _ => false,
            });
    }

    /// <summary>
    /// Диграф: в М §8.2 отдельного критерия нет, головная карточка <c>write:sound&gt;digraph</c> — как у буквы;
    /// применяется лестница буквы с теми же числами (решение до ответа методиста).
    /// </summary>
    public StatusDecision EvaluateDigraph(LetterStatusInput input) => EvaluateLetter(input);

    /// <summary>
    /// Заглавная: «освоена» по сниженному критерию — ≥ 2 верных в изоляции (L1/L0) в ≥ 2 днях; ≥ 2 верных применения в начале фразы
    /// (без обводки и диагностики); процесс верен не реже заданной доли из последних N <b>оценённых</b> попыток
    /// (оценённая — с известным <c>ProcessOk</c> или процессной ошибкой; если оценённых меньше окна, критерий не выполнен);
    /// форма засчитываемых попыток не ниже порога. «Устойчива» и «автоматизирована» не требуются: выше «освоена» не поднимается.
    /// Понижение «освоена» → «знакома» — как у буквы.
    /// </summary>
    public StatusDecision EvaluateCapital(CapitalStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return RunLadder(
            input.Current,
            MasteryStatus.Mastered,
            input.Attempts,
            input.LastProcessedAttemptId,
            input.HistoryComplete,
            input.HistoryCutoffId,
            null,
            input.DemoShown && input.CopyDone,
            (next, ctx) => next switch
            {
                MasteryStatus.Familiar => FamiliarMet(ctx),
                MasteryStatus.Mastered => CapitalMasteredMet(ctx),
                _ => false,
            });
    }

    /// <summary>
    /// Соединение (семейство): «освоено» — ≥ 5 верных экземпляров в ≥ 3 разных парах и ≥ 2 днях (JF9: ≥ 3 экземпляров в ≥ 2 парах).
    /// «Верный экземпляр» — исход <c>correct</c> по соединению (отрыв, вход, высота и угол уже учтены оценщиком); обводка и диагностика не считаются.
    /// «Знакомо» — столько верных по памяти, сколько требует <c>familiar.correctFromMemory</c>; выше «освоена» не поднимается;
    /// понижение «освоена» → «знакома» — как у буквы.
    /// </summary>
    public StatusDecision EvaluateJoin(JoinStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return RunLadder(
            input.Current,
            MasteryStatus.Mastered,
            input.Attempts,
            input.LastProcessedAttemptId,
            input.HistoryComplete,
            input.HistoryCutoffId,
            null,
            input.DemoShown && input.CopyDone,
            (next, ctx) => next switch
            {
                MasteryStatus.Familiar => FamiliarMet(ctx),
                MasteryStatus.Mastered => JoinMasteredMet(ctx, input.IsJf9),
                _ => false,
            });
    }

    /// <summary>
    /// Слово: «изучается» — слово активно; «освоено по написанию» — ≥ 2 верных диктанта в ≥ 2 разных днях.
    /// Верный диктант (решение по В27): режим диктанта, исход <c>correct</c> или <c>slow</c> (не <c>wrong</c>), все графемы верны,
    /// нет стоп-ошибок в буквах, лишних отрывов не больше допустимого. Критерий по значению отдельный: карточка значения
    /// в коробке ≥ <c>meaningBox</c> — флаг <see cref="WordStatusDecision.MeaningMastered"/>, на статус по написанию он не влияет (М §8.2, §14.1).
    /// Понижений у слова в М §8.2 нет: «освоено» остаётся.
    /// </summary>
    public WordStatusDecision EvaluateWord(WordStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Current is not (MasteryStatus.Locked or MasteryStatus.Learning or MasteryStatus.Mastered))
        {
            throw new ArgumentException($"A word has no status {input.Current}.", nameof(input));
        }

        var counted = Counted(input.Attempts);
        var dictations = counted.Where(a => a.Mode == AttemptMode.Dictation && a.Outcome is AttemptOutcome.Correct or AttemptOutcome.Slow
            && a.AllGraphemesCorrect && a.Stop == StopErrorKind.None && a.ExtraLifts <= _cfg.WordExtraLiftsAllowed).ToList();
        bool spelled = dictations.Count >= _cfg.WordCorrectDictations
            && dictations.Select(a => a.Date).Distinct().Count() >= _cfg.WordDistinctDays;
        var computed = spelled ? MasteryStatus.Mastered : input.Active ? MasteryStatus.Learning : MasteryStatus.Locked;
        var result = input.Current > computed ? input.Current : computed;
        bool meaning = input.MeaningBox is { } box && box >= _cfg.WordMeaningBox;
        return new WordStatusDecision(result, input.Current, result > input.Current ? StatusReason.Promoted : StatusReason.Unchanged, meaning);
    }

    // --- критерии входа на ступень (fresh — попытки после границы истории, counted — все учтённые до текущей включительно) ---

    private bool FamiliarMet(LadderContext ctx) => ctx.Fresh.Count(FromMemoryCorrect) >= _cfg.FamiliarCorrect;

    private bool LetterMasteredMet(LadderContext ctx)
    {
        var good = ctx.Fresh.Where(a => FromMemoryCorrect(a) && FormAtLeast(a, _cfg.MasteredMinForm)).ToList();
        return good.Count >= _cfg.MasteredCorrect
            && good.Select(a => a.Date).Distinct().Count() >= _cfg.MasteredDistinctDays
            && (!_cfg.MasteredRequiresDictation || good.Any(a => a.Mode == AttemptMode.Dictation && a.Context is LetterContext.WordFirst or LetterContext.WordInner));
    }

    private bool StableMet(LadderContext ctx, int headBox, int contexts) =>
        headBox >= _cfg.StableHeadMinBox
        && contexts >= _cfg.StableMinContexts
        && CleanWindow(ctx.Counted)
        && ctx.Fresh.Any(a => a.Level == SupportLevel.L0 && FromMemoryCorrect(a) && a.HeadReviewIntervalDays >= _cfg.StableMinIntervalDays);

    // Последние N учтённых попыток (вся история, не только после границы) без стоп-ошибок и подстановок; неполное окно — не выполнено.
    private bool CleanWindow(List<StatusAttempt> counted)
    {
        int n = _cfg.StableCleanLastN;
        return counted.Count >= n && counted.Skip(counted.Count - n).All(a => a.Stop == StopErrorKind.None && !a.CrossAlphabetSubstitution);
    }

    // Спринты после входа в «устойчива»: подряд идущие занятия, в каждом все спринт-попытки с верным процессом и формой.
    private bool AutomatedMet(LadderContext ctx)
    {
        var sprints = ctx.Fresh
            .Where(a => a.Mode == AttemptMode.Sprint && a.Session is not null && (ctx.StableSince is not { } since || a.Id > since))
            .ToList();
        var sessions = new List<(long Session, bool Ok)>();
        foreach (var a in sprints)
        {
            bool ok = a.ProcessOk == true && a.Outcome != AttemptOutcome.Wrong && a.Stop == StopErrorKind.None && FormAtLeast(a, _cfg.AutomatedMinForm);
            if (sessions.Count > 0 && sessions[^1].Session == a.Session)
            {
                sessions[^1] = (a.Session!.Value, sessions[^1].Ok && ok);
            }
            else
            {
                sessions.Add((a.Session!.Value, ok));
            }
        }

        var tail = sessions.TakeLast(_cfg.AutomatedSprintsInRow).ToList();
        return tail.Count == _cfg.AutomatedSprintsInRow && tail.All(s => s.Ok) && tail.Select(s => s.Session).Distinct().Count() == tail.Count;
    }

    private bool CapitalMasteredMet(LadderContext ctx)
    {
        var good = ctx.Fresh.Where(a => FromMemoryCorrect(a) && FormAtLeast(a, _cfg.CapitalMinForm)).ToList();
        var isolated = good.Where(a => a.Context == LetterContext.Isolated).ToList();
        int phrase = ctx.Fresh.Count(a => a.PhraseStart && a.Outcome == AttemptOutcome.Correct
            && a.Mode is not (AttemptMode.Trace or AttemptMode.Diagnostic) && FormAtLeast(a, _cfg.CapitalMinForm));
        var window = ctx.Counted.Where(a => a.ProcessOk.HasValue || a.ProcessError).TakeLast(_cfg.CapitalProcessWindow).ToList();
        bool processOk = window.Count >= _cfg.CapitalProcessWindow
            && window.Count(a => !a.ProcessError) >= _cfg.CapitalProcessShare * window.Count - Epsilon;
        return isolated.Count >= _cfg.CapitalIsolatedCorrect
            && isolated.Select(a => a.Date).Distinct().Count() >= _cfg.CapitalDistinctDays
            && phrase >= _cfg.CapitalPhraseStartUses
            && processOk;
    }

    private bool JoinMasteredMet(LadderContext ctx, bool jf9)
    {
        var instances = ctx.Fresh.Where(a => a.Outcome == AttemptOutcome.Correct && a.Mode is not (AttemptMode.Trace or AttemptMode.Diagnostic)).ToList();
        int need = jf9 ? _cfg.Jf9CorrectInstances : _cfg.JoinCorrectInstances;
        int needPairs = jf9 ? _cfg.Jf9DistinctPairs : _cfg.JoinDistinctPairs;
        return instances.Count >= need
            && instances.Where(a => a.Pair is not null).Select(a => a.Pair).Distinct().Count() >= needPairs
            && instances.Select(a => a.Date).Distinct().Count() >= _cfg.JoinDistinctDays;
    }

    // --- движок лестницы ---

    private sealed record LadderContext(List<StatusAttempt> Counted, List<StatusAttempt> Fresh, long? StableSince);

    private StatusDecision RunLadder(
        MasteryStatus start,
        MasteryStatus max,
        IReadOnlyList<StatusAttempt> attempts,
        long? lastProcessed,
        bool historyComplete,
        long? cutoff,
        long? stableSince,
        bool learningReady,
        Func<MasteryStatus, LadderContext, bool> entered)
    {
        if (start > max)
        {
            throw new ArgumentException($"Status {start} is not reachable for this kind of element.", nameof(start));
        }

        CheckOrder(attempts);
        if (lastProcessed is null && start > MasteryStatus.Learning)
        {
            throw new ArgumentException($"LastProcessedAttemptId is required for status {start}: null is allowed only for a new element.", nameof(lastProcessed));
        }

        if (!historyComplete && lastProcessed is { } last && attempts.Count > 0 && attempts[0].Id > last + 1)
        {
            throw new ArgumentException(
                $"History has a gap: the earliest attempt {attempts[0].Id} follows the last processed {last}, but HistoryComplete is false.",
                nameof(attempts));
        }

        var current = start;
        var transitions = new List<StatusTransition>();
        long? processed = lastProcessed;
        if (current == MasteryStatus.Locked && learningReady)
        {
            transitions.Add(new StatusTransition(null, current, MasteryStatus.Learning, StatusReason.Promoted));
            current = MasteryStatus.Learning;
        }

        for (int i = 0; i < attempts.Count; i++)
        {
            var k = attempts[i];
            if (lastProcessed is { } done && k.Id <= done)
            {
                continue;
            }

            processed = k.Id;
            if (!IsCounted(k))
            {
                continue;
            }

            var counted = attempts.Take(i + 1).Where(IsCounted).ToList();
            var fresh = cutoff is { } c ? counted.Where(a => a.Id > c).ToList() : counted;

            if (cutoff is not { } cut || k.Id > cut)
            {
                if (current >= MasteryStatus.Stable)
                {
                    if (k.Level == SupportLevel.L0 && IsDemotingStop(k))
                    {
                        transitions.Add(new StatusTransition(k.Id, current, MasteryStatus.Mastered, StatusReason.DemotedStopErrorOnL0));
                        (current, cutoff, stableSince) = (MasteryStatus.Mastered, k.Id, null);
                        continue;
                    }

                    if (k.Mode == AttemptMode.Sprint && k.ProcessError && _cfg.ProcessErrorsHard)
                    {
                        transitions.Add(new StatusTransition(k.Id, current, MasteryStatus.Mastered, StatusReason.DemotedProcessErrorInSprint));
                        (current, cutoff, stableSince) = (MasteryStatus.Mastered, k.Id, null);
                        continue;
                    }
                }

                if (current == MasteryStatus.Mastered && InARow(counted, _cfg.DemoteStopErrorsInRow))
                {
                    transitions.Add(new StatusTransition(k.Id, current, MasteryStatus.Familiar, StatusReason.DemotedStopErrorsInRow));
                    (current, cutoff, stableSince) = (MasteryStatus.Familiar, k.Id, null);
                    continue;
                }
            }

            if (current >= MasteryStatus.Learning && current < max && entered(current + 1, new LadderContext(counted, fresh, stableSince)))
            {
                transitions.Add(new StatusTransition(k.Id, current, current + 1, StatusReason.Promoted));
                current++;
                if (current == MasteryStatus.Stable)
                {
                    stableSince = k.Id;
                }
            }
        }

        return new StatusDecision(current, start, NetReason(start, current, transitions), cutoff, processed, stableSince) { Transitions = transitions };
    }

    // Причина итога — последний переход в сторону итогового изменения; при неизменном статусе — Unchanged (понижение и возврат видны в Transitions).
    private static StatusReason NetReason(MasteryStatus start, MasteryStatus end, List<StatusTransition> transitions)
    {
        if (end == start)
        {
            return StatusReason.Unchanged;
        }

        var last = transitions.LastOrDefault(t => end > start ? t.To > t.From : t.To < t.From);
        return last?.Reason ?? StatusReason.Unchanged;
    }

    // Последние n учтённых попыток — стоп-ошибки, все в одном занятии (попытки без занятия в «подряд» не идут).
    private bool InARow(List<StatusAttempt> counted, int n)
    {
        if (counted.Count < n)
        {
            return false;
        }

        var tail = counted.Skip(counted.Count - n).ToList();
        return tail.All(a => IsDemotingStop(a) && a.Session is not null) && tail.All(a => a.Session == tail[0].Session);
    }

    // Процессная стоп-ошибка понижает, только когда точность оценщика подтверждена (FR-7: processErrorsHard).
    private bool IsDemotingStop(StatusAttempt a) =>
        a.Stop == StopErrorKind.Other || (a.Stop == StopErrorKind.Process && _cfg.ProcessErrorsHard);

    private static bool FromMemoryCorrect(StatusAttempt a) =>
        a.Outcome == AttemptOutcome.Correct
        && a.Level is SupportLevel.L1 or SupportLevel.L0
        && a.Mode is AttemptMode.Memory or AttemptMode.Dictation or AttemptMode.Sprint;

    private static bool FormAtLeast(StatusAttempt a, double min) => a.Form is { } f && f >= min - Epsilon;

    private static bool IsCounted(StatusAttempt a) => !a.MeasurementOnly && a.Confidence != Confidence.Low;

    private static void CheckOrder(IReadOnlyList<StatusAttempt> attempts)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        for (int i = 1; i < attempts.Count; i++)
        {
            if (attempts[i].Id <= attempts[i - 1].Id)
            {
                throw new ArgumentException("Attempts must be ordered by strictly increasing Id.", nameof(attempts));
            }
        }
    }

    private static List<StatusAttempt> Counted(IReadOnlyList<StatusAttempt> attempts)
    {
        CheckOrder(attempts);
        return attempts.Where(IsCounted).ToList();
    }
}
