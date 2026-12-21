using System.Collections.Immutable;

namespace PenForLang.Learner;

/// <summary>Состояния цикла исправления (ARCHITECTURE.md §4.7; хранится в <c>item_state.repair_json</c> строковыми кодами, см. <see cref="RepairStateCodec"/>).</summary>
public enum RepairStage
{
    /// <summary>Цикла нет, флага для родителя нет.</summary>
    Idle,

    /// <summary>Цикл запущен, ждёт слота исправления в следующей сессии.</summary>
    Triggered,

    /// <summary>Осознание: E06, своя траектория рядом с эталоном.</summary>
    Awareness,

    /// <summary>Медленное исполнение под жёстким контролем (E03/E04, L4–L3, мгновенный сигнал).</summary>
    SlowControlled,

    /// <summary>Вперемешку с другими буквами.</summary>
    Interleaved,

    /// <summary>Перенос в пару и слово.</summary>
    Transfer,

    /// <summary>Проверка под скоростью назначена на дату не раньше срока.</summary>
    SpeedCheckDue,

    /// <summary>
    /// Цикла нет, флаг для родителя поднят. Решение оркестратора, вопрос методисту открыт: флаг — уведомление,
    /// работа с буквой не останавливается — ошибки копятся как в <see cref="Idle"/> и снова запускают цикл.
    /// </summary>
    Flagged,
}

/// <summary>Виды событий цикла исправления.</summary>
public enum RepairEventKind
{
    /// <summary>В сессии форма верна, процесс неверен.</summary>
    ProcessError,

    /// <summary>В сессии процесс верен. Принимается в любом состоянии и ничего не меняет: порог М §4.5 — «в ≥ 2 сессиях», без «подряд».</summary>
    ProcessCorrect,

    /// <summary>Диагностика поставила флаг «печатная привычка» (М §4.5).</summary>
    PrintHabitFlagged,

    /// <summary>Открыт слот исправления в сессии (планировщик ставит E06). Допустим во всех рабочих состояниях цикла, раз за сессию.</summary>
    RepairSlotOpened,

    /// <summary>E06 выполнено.</summary>
    AwarenessCompleted,

    /// <summary>Попытка медленного исполнения (E03/E04 на L4–L3).</summary>
    SlowAttempt,

    /// <summary>Попытка буквы вперемешку.</summary>
    InterleavedAttempt,

    /// <summary>Попытка в паре.</summary>
    TransferPairAttempt,

    /// <summary>Попытка в слове.</summary>
    TransferWordAttempt,

    /// <summary>Проверка под скоростью (спринт или E07): направление верно или нет.</summary>
    SpeedCheck,

    /// <summary>Родитель или учитель снял флаг: признак снимается, счётчик циклов обнуляется. Решение оркестратора, вопрос методисту открыт.</summary>
    FlagCleared,
}

/// <summary>Почему событие отклонено: состояние при этом не меняется.</summary>
public enum RepairRefusal
{
    /// <summary>В этом состоянии такого события не ждут.</summary>
    NotExpectedInState,

    /// <summary>Цикл уже идёт: новый запуск не нужен.</summary>
    AlreadyInCycle,

    /// <summary>Флага нет — снимать нечего.</summary>
    NotFlagged,

    /// <summary>Слишком рано: та же сессия, что запуск, или срок проверки не наступил.</summary>
    TooEarly,

    /// <summary>Событие уже обработано: сессия учтена или идентификатор попытки не больше последнего.</summary>
    DuplicateEvent,

    /// <summary>
    /// Номер сессии меньше уже обработанного для этапов цикла; для ошибки процесса — не больше сессии, на которой закончился предыдущий цикл
    /// (повторная доставка старой ошибки не должна запускать ложный цикл).
    /// </summary>
    StaleSession,

    /// <summary>Цикл по флагу «печатная привычка» для этой буквы уже запускался; повторно флаг цикл не запускает.</summary>
    PrintHabitAlreadyUsed,

    /// <summary>Событие-попытка с идентификатором не больше нуля: идентификатор обязателен и положителен.</summary>
    InvalidAttemptId,
}

/// <summary>Событие цикла исправления: все даты, номера занятий и идентификаторы приходят снаружи.</summary>
/// <param name="Kind">Вид события.</param>
/// <param name="SessionNumber">Номер занятия, в котором оно случилось.</param>
/// <param name="Date">Календарная дата.</param>
/// <param name="Correct">Для попыток и проверки: верно ли (направление, процесс).</param>
/// <param name="AttemptId">
/// Для попыток и проверки: положительный возрастающий идентификатор; не больше нуля — <see cref="RepairRefusal.InvalidAttemptId"/>,
/// не больше последнего обработанного — повтор доставки. Значения по умолчанию нет: у попытки идентификатор задают явно.
/// </param>
public readonly record struct RepairEvent(RepairEventKind Kind, int SessionNumber, DateOnly Date, bool Correct, long AttemptId)
{
    /// <summary>
    /// Событие без идентификатора попытки (запуск, слот, E06, снятие флага…). Если так создать событие-попытку, автомат отклонит его
    /// как <see cref="RepairRefusal.InvalidAttemptId"/>.
    /// </summary>
    public RepairEvent(RepairEventKind kind, int sessionNumber, DateOnly date, bool correct = true)
        : this(kind, sessionNumber, date, correct, 0)
    {
    }

    /// <summary>Событие несёт идентификатор попытки и защищено от повторной доставки.</summary>
    public static bool IsAttempt(RepairEventKind kind) =>
        kind is RepairEventKind.SlowAttempt or RepairEventKind.InterleavedAttempt
            or RepairEventKind.TransferPairAttempt or RepairEventKind.TransferWordAttempt or RepairEventKind.SpeedCheck;

    /// <summary>Форма верна, процесс неверен.</summary>
    public static RepairEvent ProcessError(int session, DateOnly date) => new(RepairEventKind.ProcessError, session, date);

    /// <summary>Процесс верен.</summary>
    public static RepairEvent ProcessCorrect(int session, DateOnly date) => new(RepairEventKind.ProcessCorrect, session, date);

    /// <summary>Флаг «печатная привычка».</summary>
    public static RepairEvent PrintHabitFlagged(int session, DateOnly date) => new(RepairEventKind.PrintHabitFlagged, session, date);

    /// <summary>Открыт слот исправления.</summary>
    public static RepairEvent RepairSlotOpened(int session, DateOnly date) => new(RepairEventKind.RepairSlotOpened, session, date);

    /// <summary>E06 выполнено.</summary>
    public static RepairEvent AwarenessCompleted(int session, DateOnly date) => new(RepairEventKind.AwarenessCompleted, session, date);

    /// <summary>Попытка медленного исполнения.</summary>
    public static RepairEvent SlowAttempt(int session, DateOnly date, bool correct, long attemptId) => new(RepairEventKind.SlowAttempt, session, date, correct, attemptId);

    /// <summary>Попытка вперемешку.</summary>
    public static RepairEvent InterleavedAttempt(int session, DateOnly date, bool correct, long attemptId) => new(RepairEventKind.InterleavedAttempt, session, date, correct, attemptId);

    /// <summary>Попытка в паре.</summary>
    public static RepairEvent TransferPairAttempt(int session, DateOnly date, bool correct, long attemptId) => new(RepairEventKind.TransferPairAttempt, session, date, correct, attemptId);

    /// <summary>Попытка в слове.</summary>
    public static RepairEvent TransferWordAttempt(int session, DateOnly date, bool correct, long attemptId) => new(RepairEventKind.TransferWordAttempt, session, date, correct, attemptId);

    /// <summary>Проверка под скоростью.</summary>
    public static RepairEvent SpeedCheck(int session, DateOnly date, bool directionCorrect, long attemptId) => new(RepairEventKind.SpeedCheck, session, date, directionCorrect, attemptId);

    /// <summary>Флаг снят.</summary>
    public static RepairEvent FlagCleared(int session, DateOnly date) => new(RepairEventKind.FlagCleared, session, date);
}

/// <summary>Состояние цикла одной буквы (то, что планировщик читает из <c>repair_json</c>; запись — <see cref="RepairStateCodec"/>).</summary>
/// <param name="Stage">Текущее состояние.</param>
/// <param name="Cycles">Безуспешных циклов с последнего сброса (успех или снятие флага).</param>
/// <param name="ProcessErrorSessions">В Idle и Flagged: различные сессии с процессной ошибкой, ещё не запустившие цикл.</param>
/// <param name="TriggeredInSession">Наибольший номер сессии, в которой цикл запущен или засчитан безуспешным; слот — строго позже.</param>
/// <param name="LastSession">Наибольший номер сессии среди обработанных событий цикла; меньшие номера отклоняются.</param>
/// <param name="LastSlotSession">Сессия последнего слота исправления (слот — раз за сессию).</param>
/// <param name="SlotsInCycle">Слотов исправления в текущем цикле.</param>
/// <param name="StageStreak">В SlowControlled: верных подряд.</param>
/// <param name="PairDone">В Transfer: верно в паре.</param>
/// <param name="WordDone">В Transfer: верно в слове.</param>
/// <param name="TransferLastDate">В Transfer: наибольшая дата попытки переноса.</param>
/// <param name="SpeedCheckDueOn">В SpeedCheckDue: не раньше этой даты.</param>
/// <param name="ParentFlagRaised">Флаг для родителя поднят и не снят; успешная проверка его не снимает.</param>
/// <param name="PrintHabitCycleStarted">Цикл по флагу «печатная привычка» уже запускался.</param>
/// <param name="LastAttemptId">Последний обработанный идентификатор попытки.</param>
public sealed record RepairState(
    RepairStage Stage,
    int Cycles,
    ImmutableArray<int> ProcessErrorSessions,
    int? TriggeredInSession,
    int? LastSession,
    int? LastSlotSession,
    int SlotsInCycle,
    int StageStreak,
    bool PairDone,
    bool WordDone,
    DateOnly? TransferLastDate,
    DateOnly? SpeedCheckDueOn,
    bool ParentFlagRaised,
    bool PrintHabitCycleStarted,
    long? LastAttemptId)
{
    /// <summary>Начальное состояние: цикла нет.</summary>
    public static RepairState Initial { get; } = new(RepairStage.Idle, 0, [], null, null, null, 0, 0, false, false, null, null, false, false, null);

    /// <summary>Равенство по значению, включая содержимое массива сессий.</summary>
    public bool Equals(RepairState? other) =>
        other is not null
        && Stage == other.Stage && Cycles == other.Cycles
        && ProcessErrorSessions.AsSpan().SequenceEqual(other.ProcessErrorSessions.AsSpan())
        && TriggeredInSession == other.TriggeredInSession && LastSession == other.LastSession
        && LastSlotSession == other.LastSlotSession && SlotsInCycle == other.SlotsInCycle
        && StageStreak == other.StageStreak && PairDone == other.PairDone && WordDone == other.WordDone
        && TransferLastDate == other.TransferLastDate && SpeedCheckDueOn == other.SpeedCheckDueOn
        && ParentFlagRaised == other.ParentFlagRaised && PrintHabitCycleStarted == other.PrintHabitCycleStarted
        && LastAttemptId == other.LastAttemptId;

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Stage);
        hash.Add(Cycles);
        foreach (int s in ProcessErrorSessions)
        {
            hash.Add(s);
        }

        hash.Add(TriggeredInSession);
        hash.Add(LastSession);
        hash.Add(LastAttemptId);
        return hash.ToHashCode();
    }
}

/// <summary>Виды действий, которые автомат просит выполнить снаружи.</summary>
public enum RepairActionKind
{
    /// <summary>Поставить слот исправления в следующую сессию (E06, М §8.4 п. 2).</summary>
    ScheduleRepairSlot,

    /// <summary>Назначить проверку под скоростью не раньше даты.</summary>
    ScheduleSpeedCheck,

    /// <summary>Показать родителю флаг: понаблюдать за письмом буквы на бумаге (М §4.5). Выдаётся один раз, пока флаг не снят.</summary>
    RaiseParentFlag,

    /// <summary>Убрать флаг с дашборда родителя.</summary>
    ClearParentFlag,
}

/// <summary>Действие автомата.</summary>
/// <param name="Kind">Вид.</param>
/// <param name="Date">Для <see cref="RepairActionKind.ScheduleSpeedCheck"/> — не раньше этой даты.</param>
/// <param name="Cycles">Для <see cref="RepairActionKind.RaiseParentFlag"/> — сколько циклов не помогло.</param>
public readonly record struct RepairAction(RepairActionKind Kind, DateOnly? Date = null, int Cycles = 0);

/// <summary>Результат шага: новое состояние, действия или отказ (тогда состояние прежнее, действий нет).</summary>
/// <param name="State">Состояние после шага.</param>
/// <param name="Actions">Действия.</param>
/// <param name="Refusal">Причина отказа; <see langword="null"/>, если событие принято.</param>
public sealed record RepairStep(RepairState State, ImmutableArray<RepairAction> Actions, RepairRefusal? Refusal)
{
    /// <summary>Событие принято.</summary>
    public bool Accepted => Refusal is null;
}
