using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Infrastructure.Storage;

// Порты хранения R4. Объявлены internal внутри Infrastructure: контракты T1.35 в Application ещё не утверждены (предложение — в отчёте R4).
// Все методы синхронные: SQLite однопоточна по записи, обёртку в Channel<T> (§2.5) делает корень композиции.

internal interface IProfileRepository
{
    long Create(NewProfile profile);

    StoredProfile? Get(long profileId);
}

internal interface ISessionRepository
{
    long Start(long profileId, NewSession session);

    void End(long sessionId, string endReason, int? activeMs);

    StoredSession? Get(long sessionId);
}

internal interface IAttemptRepository
{
    /// <summary>Пишет попытку и возвращает её номер. Занятие обязано существовать (внешний ключ).</summary>
    long Insert(long profileId, long sessionId, AttemptRecord attempt);

    StoredAttempt? Get(long attemptId);

    /// <summary>История элемента по возрастанию номера попытки.</summary>
    IReadOnlyList<StoredAttempt> History(long profileId, ItemId item);

    int Count(long profileId);
}

internal interface IItemStateRepository
{
    ItemProgress? Get(long profileId, ItemId item);

    /// <summary>Вставка или замена строки <c>item_state</c>.</summary>
    void Save(long profileId, ItemProgress progress);
}

internal interface ICardRepository
{
    CardState? Get(long profileId, ItemId item, CardKind kind);

    /// <summary>Вставка или замена карточки; строка <c>item_state</c> элемента обязана уже быть.</summary>
    void Save(long profileId, CardState card);

    IReadOnlyList<CardState> Due(long profileId, DateOnly date);
}

internal interface IPauseRepository
{
    /// <summary>Окно замеров каждого вида пауз, восстановленное через <see cref="PauseLedger.Restore"/>.</summary>
    PauseLedger Load(long profileId, PauseLedgerConfig config);

    void Save(long profileId, PauseLedger ledger, DateOnly updatedOn);
}

/// <summary>
/// Единица работы: все репозитории на одной транзакции. Без <see cref="Commit"/> при <see cref="IDisposable.Dispose"/> — откат.
/// </summary>
internal interface IProgressTransaction : IDisposable
{
    IProfileRepository Profiles { get; }

    ISessionRepository Sessions { get; }

    IAttemptRepository Attempts { get; }

    IItemStateRepository Items { get; }

    ICardRepository Cards { get; }

    IPauseRepository Pauses { get; }

    void Commit();
}

internal interface IProgressDatabase : IDisposable
{
    /// <summary>Начинает транзакцию (чтение и запись; чтение без <see cref="IProgressTransaction.Commit"/> тоже допустимо).</summary>
    IProgressTransaction Begin();
}
