using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Application.Knowledge;

/// <summary>
/// Состояние знаний, с которым работает <see cref="KnowledgeUpdater"/>: профиль и занятие уже выбраны реализацией.
/// Одна реализация — на транзакции базы (<see cref="TransactionKnowledgeState"/>), другая — в памяти (<see cref="InMemoryKnowledgeState"/>).
/// </summary>
public interface IKnowledgeState
{
    /// <summary>Состояние элемента; <c>null</c>, если элемент не встречался.</summary>
    ItemProgress? Item(ItemId item);

    /// <summary>Карточка элемента; <c>null</c>, если её нет.</summary>
    CardState? Card(ItemId item, CardKind kind);

    /// <summary>История элемента по возрастанию номера попытки.</summary>
    IReadOnlyList<StoredAttempt> History(ItemId item);

    /// <summary>Вставляет или заменяет состояние элемента (до карточек этого элемента).</summary>
    void Put(ItemProgress progress);

    /// <summary>Вставляет или заменяет карточку; состояние элемента обязано уже быть.</summary>
    void Put(CardState card);

    /// <summary>Пишет попытку в журнал и возвращает её номер.</summary>
    long AddAttempt(StoredAttemptRecord attempt);
}

/// <summary>Состояние знаний на транзакции базы: профиль и занятие фиксированы.</summary>
/// <param name="tx">Открытая транзакция; фиксирует её вызывающий.</param>
/// <param name="profileId">Профиль.</param>
/// <param name="sessionId">Занятие, к которому относятся попытки.</param>
public sealed class TransactionKnowledgeState(IProgressTransaction tx, long profileId, long sessionId) : IKnowledgeState
{
    /// <inheritdoc />
    public ItemProgress? Item(ItemId item) => tx.Items.Get(profileId, item);

    /// <inheritdoc />
    public CardState? Card(ItemId item, CardKind kind) => tx.Cards.Get(profileId, item, kind);

    /// <inheritdoc />
    public IReadOnlyList<StoredAttempt> History(ItemId item) => tx.Attempts.History(profileId, item);

    /// <inheritdoc />
    public void Put(ItemProgress progress) => tx.Items.Save(profileId, progress);

    /// <inheritdoc />
    public void Put(CardState card) => tx.Cards.Save(profileId, card);

    /// <inheritdoc />
    public long AddAttempt(StoredAttemptRecord attempt) => tx.Attempts.Insert(profileId, sessionId, attempt);
}

/// <summary>
/// Состояние знаний в памяти: эталон «без базы» для тестов и режимов без хранилища.
/// Номера попыток — 1, 2, 3… как у <c>INTEGER PRIMARY KEY</c>.
/// </summary>
/// <param name="profileId">Номер профиля в записях попыток.</param>
/// <param name="sessionId">Номер занятия в записях попыток.</param>
public sealed class InMemoryKnowledgeState(long profileId = 1, long sessionId = 1) : IKnowledgeState
{
    private readonly Dictionary<ItemId, ItemProgress> _items = [];
    private readonly Dictionary<(ItemId, CardKind), CardState> _cards = [];
    private readonly List<StoredAttempt> _attempts = [];

    /// <summary>Все элементы (порядок не определён).</summary>
    public IReadOnlyCollection<ItemProgress> Items => _items.Values;

    /// <summary>Все карточки (порядок не определён).</summary>
    public IReadOnlyCollection<CardState> Cards => _cards.Values;

    /// <summary>Все попытки по возрастанию номера.</summary>
    public IReadOnlyList<StoredAttempt> Attempts => _attempts;

    /// <inheritdoc />
    public ItemProgress? Item(ItemId item) => _items.GetValueOrDefault(item);

    /// <inheritdoc />
    public CardState? Card(ItemId item, CardKind kind) => _cards.GetValueOrDefault((item, kind));

    /// <inheritdoc />
    public IReadOnlyList<StoredAttempt> History(ItemId item) => [.. _attempts.Where(a => a.Record.Facts.Item == item)];

    /// <inheritdoc />
    public void Put(ItemProgress progress) => _items[progress.Item] = progress;

    /// <inheritdoc />
    public void Put(CardState card) => _cards[(card.Item, card.Kind)] = card;

    /// <inheritdoc />
    public long AddAttempt(StoredAttemptRecord attempt)
    {
        long id = _attempts.Count + 1;
        _attempts.Add(new StoredAttempt(id, profileId, sessionId, default, attempt));
        return id;
    }
}
