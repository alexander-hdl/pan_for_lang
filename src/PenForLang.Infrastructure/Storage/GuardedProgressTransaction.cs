using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Infrastructure.Storage;

/// <summary>
/// Оболочка над <see cref="SqliteProgressTransaction"/>: любой сбой SQLite или соединения в операции порта и в <see cref="Commit"/>
/// выходит наружу как <see cref="StorageException"/> с ключом причины (<see cref="StorageKeys"/>), исходное исключение — в <see cref="Exception.InnerException"/>.
/// <see cref="Dispose"/> не бросает.
/// </summary>
internal sealed class GuardedProgressTransaction(SqliteProgressTransaction inner) : IProgressTransaction, IProfileRepository, ISessionRepository,
    IAttemptRepository, IItemStateRepository, ICardRepository, IPauseRepository
{
    public IProfileRepository Profiles => this;

    public ISessionRepository Sessions => this;

    public IAttemptRepository Attempts => this;

    public IItemStateRepository Items => this;

    public ICardRepository Cards => this;

    public IPauseRepository Pauses => this;

    public void Commit() => StorageGuard.Run(inner.Commit);

    public void Dispose() => inner.Dispose();

    long IProfileRepository.Create(NewProfile profile) => StorageGuard.Run(() => inner.Profiles.Create(profile));

    StoredProfile? IProfileRepository.Get(long profileId) => StorageGuard.Run(() => inner.Profiles.Get(profileId));

    StoredProfile? IProfileRepository.FirstOrDefault() => StorageGuard.Run(() => inner.Profiles.FirstOrDefault());

    long ISessionRepository.Start(long profileId, NewSession session) => StorageGuard.Run(() => inner.Sessions.Start(profileId, session));

    void ISessionRepository.End(long sessionId, string endReason, int? activeMs) => StorageGuard.Run(() => inner.Sessions.End(sessionId, endReason, activeMs));

    StoredSession? ISessionRepository.Get(long sessionId) => StorageGuard.Run(() => inner.Sessions.Get(sessionId));

    int ISessionRepository.CountOnDate(long profileId, DateOnly date) => StorageGuard.Run(() => inner.Sessions.CountOnDate(profileId, date));

    long IAttemptRepository.Insert(long profileId, long sessionId, StoredAttemptRecord attempt) => StorageGuard.Run(() => inner.Attempts.Insert(profileId, sessionId, attempt));

    StoredAttempt? IAttemptRepository.Get(long attemptId) => StorageGuard.Run(() => inner.Attempts.Get(attemptId));

    IReadOnlyList<StoredAttempt> IAttemptRepository.History(long profileId, ItemId item) => StorageGuard.Run(() => inner.Attempts.History(profileId, item));

    int IAttemptRepository.Count(long profileId) => StorageGuard.Run(() => inner.Attempts.Count(profileId));

    IReadOnlyList<AttemptOutcome> IAttemptRepository.RecentOutcomes(long profileId, int count) => StorageGuard.Run(() => inner.Attempts.RecentOutcomes(profileId, count));

    ItemProgress? IItemStateRepository.Get(long profileId, ItemId item) => StorageGuard.Run(() => inner.Items.Get(profileId, item));

    void IItemStateRepository.Save(long profileId, ItemProgress progress) => StorageGuard.Run(() => inner.Items.Save(profileId, progress));

    IReadOnlyList<ItemProgress> IItemStateRepository.All(long profileId) => StorageGuard.Run(() => inner.Items.All(profileId));

    CardState? ICardRepository.Get(long profileId, ItemId item, CardKind kind) => StorageGuard.Run(() => inner.Cards.Get(profileId, item, kind));

    void ICardRepository.Save(long profileId, CardState card) => StorageGuard.Run(() => inner.Cards.Save(profileId, card));

    IReadOnlyList<CardState> ICardRepository.Due(long profileId, DateOnly date) => StorageGuard.Run(() => inner.Cards.Due(profileId, date));

    IReadOnlyList<CardState> ICardRepository.All(long profileId) => StorageGuard.Run(() => inner.Cards.All(profileId));

    PauseLedger IPauseRepository.Load(long profileId, PauseLedgerConfig config) => StorageGuard.Run(() => inner.Pauses.Load(profileId, config));

    void IPauseRepository.Save(long profileId, PauseLedger ledger, DateOnly updatedOn) => StorageGuard.Run(() => inner.Pauses.Save(profileId, ledger, updatedOn));
}
