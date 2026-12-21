// CA1716 (имена Get/End/Date совпадают с ключевыми словами Visual Basic): в решении только C#, VB-потребителей нет, имена общие для репозиториев.
#pragma warning disable CA1716

using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Application.Storage;

// Порты хранения (R4, перенесены в Application на этапе R5). Реализация — Infrastructure (SQLite).
// Все методы синхронные: SQLite однопоточна по записи, обёртку в Channel<T> (§2.5) делает корень композиции.

/// <summary>Профили учеников.</summary>
public interface IProfileRepository
{
    /// <summary>Создаёт профиль и возвращает его номер.</summary>
    long Create(NewProfile profile);

    /// <summary>Профиль по номеру; <c>null</c>, если нет.</summary>
    StoredProfile? Get(long profileId);

    /// <summary>Первый (по номеру) профиль; <c>null</c>, если профилей нет.</summary>
    StoredProfile? FirstOrDefault();
}

/// <summary>Занятия.</summary>
public interface ISessionRepository
{
    /// <summary>Начинает занятие и возвращает его номер.</summary>
    long Start(long profileId, NewSession session);

    /// <summary>Закрывает занятие.</summary>
    /// <exception cref="StorageException">Занятия нет.</exception>
    void End(long sessionId, string endReason, int? activeMs);

    /// <summary>Занятие по номеру; <c>null</c>, если нет.</summary>
    StoredSession? Get(long sessionId);

    /// <summary>Сколько занятий профиля начато на локальную дату (для зерна планировщика).</summary>
    int CountOnDate(long profileId, DateOnly date);
}

/// <summary>Журнал попыток.</summary>
public interface IAttemptRepository
{
    /// <summary>Пишет попытку и возвращает её номер. Занятие обязано существовать (внешний ключ).</summary>
    long Insert(long profileId, long sessionId, StoredAttemptRecord attempt);

    /// <summary>Попытка по номеру; <c>null</c>, если нет.</summary>
    StoredAttempt? Get(long attemptId);

    /// <summary>История элемента по возрастанию номера попытки.</summary>
    IReadOnlyList<StoredAttempt> History(long profileId, ItemId item);

    /// <summary>Число попыток профиля.</summary>
    int Count(long profileId);

    /// <summary>
    /// Исходы последних <paramref name="count"/> попыток профиля (окно успешности планировщика) по возрастанию номера попытки.
    /// Пробные попытки (<c>measurement_only</c>) и исход «не применимо» не учитываются.
    /// </summary>
    IReadOnlyList<AttemptOutcome> RecentOutcomes(long profileId, int count);
}

/// <summary>Состояние элементов (<c>item_state</c>).</summary>
public interface IItemStateRepository
{
    /// <summary>Состояние элемента; <c>null</c>, если элемент не встречался.</summary>
    ItemProgress? Get(long profileId, ItemId item);

    /// <summary>Вставка или замена строки <c>item_state</c>.</summary>
    void Save(long profileId, ItemProgress progress);

    /// <summary>Все элементы профиля по возрастанию идентификатора.</summary>
    IReadOnlyList<ItemProgress> All(long profileId);
}

/// <summary>Карточки (<c>card_state</c>).</summary>
public interface ICardRepository
{
    /// <summary>Карточка; <c>null</c>, если нет.</summary>
    CardState? Get(long profileId, ItemId item, CardKind kind);

    /// <summary>Вставка или замена карточки; строка <c>item_state</c> элемента обязана уже быть.</summary>
    void Save(long profileId, CardState card);

    /// <summary>Карточки, готовые к повторению на дату.</summary>
    IReadOnlyList<CardState> Due(long profileId, DateOnly date);

    /// <summary>Все карточки профиля по возрастанию (элемент, вид).</summary>
    IReadOnlyList<CardState> All(long profileId);
}

/// <summary>Паузы между штрихами (<c>pause_stats</c>).</summary>
public interface IPauseRepository
{
    /// <summary>Окно замеров каждого вида пауз, восстановленное через <see cref="PauseLedger.Restore"/>.</summary>
    PauseLedger Load(long profileId, PauseLedgerConfig config);

    /// <summary>Сохраняет окна замеров.</summary>
    void Save(long profileId, PauseLedger ledger, DateOnly updatedOn);
}

/// <summary>
/// Единица работы: все репозитории на одной транзакции. Без <see cref="Commit"/> при <see cref="IDisposable.Dispose"/> — откат.
/// </summary>
public interface IProgressTransaction : IDisposable
{
    /// <summary>Профили.</summary>
    IProfileRepository Profiles { get; }

    /// <summary>Занятия.</summary>
    ISessionRepository Sessions { get; }

    /// <summary>Попытки.</summary>
    IAttemptRepository Attempts { get; }

    /// <summary>Состояния элементов.</summary>
    IItemStateRepository Items { get; }

    /// <summary>Карточки.</summary>
    ICardRepository Cards { get; }

    /// <summary>Паузы.</summary>
    IPauseRepository Pauses { get; }

    /// <summary>Фиксирует транзакцию.</summary>
    void Commit();
}

/// <summary>База прогресса.</summary>
public interface IProgressDatabase : IDisposable
{
    /// <summary>Начинает транзакцию (чтение и запись; чтение без <see cref="IProgressTransaction.Commit"/> тоже допустимо).</summary>
    IProgressTransaction Begin();
}
