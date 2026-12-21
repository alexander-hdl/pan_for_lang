namespace PenForLang.Learner;

/// <summary>
/// Статус мастерства элемента (М §8.2; <c>item_state.status</c>, ARCHITECTURE.md §3.5).
/// Порядок значений — порядок ступеней: сравнивать можно операторами <c>&lt;</c> и <c>&gt;</c>.
/// </summary>
public enum MasteryStatus
{
    /// <summary>Закрыта: не выбирается.</summary>
    Locked,

    /// <summary>Изучается: показана демонстрация, выполнена хотя бы одна копия.</summary>
    Learning,

    /// <summary>Знакома: верно по памяти (L1 или L0).</summary>
    Familiar,

    /// <summary>Освоена.</summary>
    Mastered,

    /// <summary>Устойчива (только буква и диграф).</summary>
    Stable,

    /// <summary>Автоматизирована (только буква и диграф).</summary>
    Automated,
}

/// <summary>Причина решения о статусе (для журнала и тестов; пользовательских строк в домене нет).</summary>
public enum StatusReason
{
    /// <summary>Статус не изменился.</summary>
    Unchanged,

    /// <summary>Статус повышен: выполнен критерий входа следующей ступени.</summary>
    Promoted,

    /// <summary>Понижен до «освоена»: стоп-ошибка на L0 (М §8.2).</summary>
    DemotedStopErrorOnL0,

    /// <summary>Понижен до «освоена»: ошибка процесса в спринте (М §8.2).</summary>
    DemotedProcessErrorInSprint,

    /// <summary>Понижен до «знакома»: две стоп-ошибки подряд в одной сессии (М §8.2).</summary>
    DemotedStopErrorsInRow,
}

/// <summary>Вид стоп-ошибки попытки по отношению к правилу FR-7 (М §8.2, §8.3; ARCHITECTURE.md В22).</summary>
public enum StopErrorKind
{
    /// <summary>Стоп-ошибок нет.</summary>
    None,

    /// <summary>Процессная стоп-ошибка (P1–P3): понижает статус, только если <c>thresholds.processErrorsHard</c> включён; иначе лишь не даёт продвинуться.</summary>
    Process,

    /// <summary>Любая другая стоп-ошибка (форма, идентичность, пропуск, подстановка): понижает всегда.</summary>
    Other,
}

/// <summary>
/// Решение правила статусов. Вызывающий сохраняет <see cref="HistoryCutoffId"/>, <see cref="LastProcessedAttemptId"/> и
/// <see cref="StableSinceAttemptId"/> вместе со статусом (T1.35) и подаёт их на следующем вызове.
/// </summary>
/// <param name="Status">Новый статус.</param>
/// <param name="Previous">Статус на входе.</param>
/// <param name="Reason">
/// Причина итогового изменения: у понижения — причина последнего понижения, у повышения — <see cref="StatusReason.Promoted"/>;
/// <see cref="StatusReason.Unchanged"/>, если итоговый статус равен входному (даже при понижении и возврате внутри пакета — они в <see cref="Transitions"/>).
/// </param>
/// <param name="HistoryCutoffId">
/// Граница истории: попытки с <see cref="StatusAttempt.Id"/> не больше этого значения не участвуют в повышении
/// (иначе только что понижённый элемент повысился бы обратно по той же истории). После понижения здесь —
/// <see cref="StatusAttempt.Id"/> попытки, вызвавшей понижение.
/// </param>
/// <param name="LastProcessedAttemptId">Идентификатор последней обработанной попытки: следующий вызов обрабатывает только попытки с большим <see cref="StatusAttempt.Id"/>.</param>
/// <param name="StableSinceAttemptId">Идентификатор попытки, на которой буква стала «устойчива»; сбрасывается при понижении ниже «устойчива». Только у буквы и диграфа.</param>
public sealed record StatusDecision(
    MasteryStatus Status,
    MasteryStatus Previous,
    StatusReason Reason,
    long? HistoryCutoffId,
    long? LastProcessedAttemptId,
    long? StableSinceAttemptId = null)
{
    /// <summary>Все переходы пакета по порядку (попытка, было, стало, причина); пусто, если статус не менялся ни разу.</summary>
    public IReadOnlyList<StatusTransition> Transitions { get; init; } = [];

    /// <summary>Равенство по значению, включая <see cref="Transitions"/> (список сравнивается поэлементно).</summary>
    public bool Equals(StatusDecision? other) =>
        other is not null
        && Status == other.Status && Previous == other.Previous && Reason == other.Reason
        && HistoryCutoffId == other.HistoryCutoffId && LastProcessedAttemptId == other.LastProcessedAttemptId
        && StableSinceAttemptId == other.StableSinceAttemptId
        && Transitions.SequenceEqual(other.Transitions);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Status, Previous, Reason, HistoryCutoffId, LastProcessedAttemptId, StableSinceAttemptId, Transitions.Count);

    /// <summary>Статус ниже входного.</summary>
    public bool Demoted => Status < Previous;

    /// <summary>Статус выше входного.</summary>
    public bool Promoted => Status > Previous;
}

/// <summary>Один переход статуса внутри пакета попыток.</summary>
/// <param name="AttemptId">Попытка, вызвавшая переход; <see langword="null"/> — переход «закрыта» → «изучается» (демонстрация и копия), попытки нет.</param>
/// <param name="From">Было.</param>
/// <param name="To">Стало.</param>
/// <param name="Reason">Причина перехода.</param>
public sealed record StatusTransition(long? AttemptId, MasteryStatus From, MasteryStatus To, StatusReason Reason);

/// <summary>Решение по слову: написание (<see cref="Status"/>) и значение (<see cref="MeaningMastered"/>) — отдельные критерии (М §8.2, §14.1).</summary>
/// <param name="Status">Статус по написанию: Закрыта (слово не активно), Изучается, Освоена.</param>
/// <param name="Previous">Статус на входе.</param>
/// <param name="Reason">Причина.</param>
/// <param name="MeaningMastered">Освоено по значению: карточка значения в коробке не ниже <c>status.word.meaningBox</c>.</param>
public sealed record WordStatusDecision(MasteryStatus Status, MasteryStatus Previous, StatusReason Reason, bool MeaningMastered);
