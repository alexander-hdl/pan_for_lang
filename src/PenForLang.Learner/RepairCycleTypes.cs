using System.Collections.Immutable;

namespace PenForLang.Learner;

/// <summary>Состояния цикла исправления (ARCHITECTURE.md §4.7; хранится в <c>item_state.repair_json</c>).</summary>
public enum RepairStage
{
    /// <summary>Цикла нет.</summary>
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

    /// <summary>Флаг для родителя поставлен; автомат ждёт <see cref="RepairEventKind.FlagCleared"/>.</summary>
    Flagged,
}

/// <summary>Виды событий цикла исправления.</summary>
public enum RepairEventKind
{
    /// <summary>В сессии форма верна, процесс неверен.</summary>
    ProcessError,

    /// <summary>В сессии процесс верен (сбрасывает накопленные процессные ошибки до запуска цикла).</summary>
    ProcessCorrect,

    /// <summary>Диагностика поставила флаг «печатная привычка» (М §4.5).</summary>
    PrintHabitFlagged,

    /// <summary>Открыт слот исправления в сессии (планировщик ставит E06).</summary>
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

    /// <summary>Родитель или учитель снял флаг (в документах не описано, см. отчёт T1.22).</summary>
    FlagCleared,
}

/// <summary>Почему событие отклонено: состояние при этом не меняется.</summary>
public enum RepairRefusal
{
    /// <summary>В этом состоянии такого события не ждут (в том числе повтор уже обработанного).</summary>
    NotExpectedInState,

    /// <summary>Цикл уже идёт: новый запуск не нужен.</summary>
    AlreadyInCycle,

    /// <summary>Флаг для родителя поставлен; до его снятия автомат не работает.</summary>
    AwaitingParent,

    /// <summary>Флага нет — снимать нечего.</summary>
    NotFlagged,

    /// <summary>Слишком рано: та же сессия, что запуск, или срок проверки не наступил.</summary>
    TooEarly,

    /// <summary>Та же сессия уже учтена.</summary>
    DuplicateEvent,
}

/// <summary>Событие цикла исправления: все даты и номера занятий приходят снаружи.</summary>
/// <param name="Kind">Вид события.</param>
/// <param name="SessionNumber">Номер занятия, в котором оно случилось.</param>
/// <param name="Date">Календарная дата.</param>
/// <param name="Correct">Для попыток и проверки: верно ли (направление, процесс).</param>
public readonly record struct RepairEvent(RepairEventKind Kind, int SessionNumber, DateOnly Date, bool Correct = true)
{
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
    public static RepairEvent SlowAttempt(int session, DateOnly date, bool correct) => new(RepairEventKind.SlowAttempt, session, date, correct);

    /// <summary>Попытка вперемешку.</summary>
    public static RepairEvent InterleavedAttempt(int session, DateOnly date, bool correct) => new(RepairEventKind.InterleavedAttempt, session, date, correct);

    /// <summary>Попытка в паре.</summary>
    public static RepairEvent TransferPairAttempt(int session, DateOnly date, bool correct) => new(RepairEventKind.TransferPairAttempt, session, date, correct);

    /// <summary>Попытка в слове.</summary>
    public static RepairEvent TransferWordAttempt(int session, DateOnly date, bool correct) => new(RepairEventKind.TransferWordAttempt, session, date, correct);

    /// <summary>Проверка под скоростью.</summary>
    public static RepairEvent SpeedCheck(int session, DateOnly date, bool directionCorrect) => new(RepairEventKind.SpeedCheck, session, date, directionCorrect);

    /// <summary>Флаг снят.</summary>
    public static RepairEvent FlagCleared(int session, DateOnly date) => new(RepairEventKind.FlagCleared, session, date);
}

/// <summary>Состояние цикла одной буквы (то, что планировщик читает из <c>repair_json</c>).</summary>
/// <param name="Stage">Текущее состояние.</param>
/// <param name="Cycles">Безуспешных циклов с последнего сброса.</param>
/// <param name="ProcessErrorSessions">В Idle: сессии с процессной ошибкой (различные), ещё не запустившие цикл.</param>
/// <param name="TriggeredInSession">Сессия, в которой цикл (или его повтор) запущен; слот — строго позже.</param>
/// <param name="StageStreak">В SlowControlled: верных подряд.</param>
/// <param name="PairDone">В Transfer: верно в паре.</param>
/// <param name="WordDone">В Transfer: верно в слове.</param>
/// <param name="SpeedCheckDueOn">В SpeedCheckDue: не раньше этой даты.</param>
public sealed record RepairState(
    RepairStage Stage,
    int Cycles,
    ImmutableArray<int> ProcessErrorSessions,
    int? TriggeredInSession,
    int StageStreak,
    bool PairDone,
    bool WordDone,
    DateOnly? SpeedCheckDueOn)
{
    /// <summary>Начальное состояние: цикла нет.</summary>
    public static RepairState Initial { get; } = new(RepairStage.Idle, 0, [], null, 0, false, false, null);
}

/// <summary>Виды действий, которые автомат просит выполнить снаружи.</summary>
public enum RepairActionKind
{
    /// <summary>Поставить слот исправления в следующую сессию (E06, М §8.4 п. 2).</summary>
    ScheduleRepairSlot,

    /// <summary>Назначить проверку под скоростью не раньше даты.</summary>
    ScheduleSpeedCheck,

    /// <summary>Показать родителю флаг: понаблюдать за письмом буквы на бумаге (М §4.5).</summary>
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
