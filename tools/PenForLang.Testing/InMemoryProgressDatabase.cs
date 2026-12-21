using System.Collections.Immutable;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Testing;

/// <summary>
/// Эталон хранилища «только в памяти» для сквозных тестов: те же порты <c>Application.Storage</c>, что у SQLite, но на словарях и списках.
/// Транзакция работает с копией состояния: <see cref="IProgressTransaction.Commit"/> подменяет состояние базы, <c>Dispose</c> без фиксации — откат.
/// Правила повторяют SQLite: номера с единицы без пропусков, внешние ключи (профиль, занятие, <c>item_state</c> под карточкой) нарушаются как
/// <see cref="StorageException"/> с <see cref="StorageKeys.Constraint"/>, порядок выдачи тот же, что у <c>ORDER BY</c> в запросах.
/// Если занятие закрыто, а затем удалено, попытки теряют номер занятия (<c>ON DELETE SET NULL</c>) — удаления в портах нет, поэтому здесь не моделируется.
/// </summary>
public sealed class InMemoryProgressDatabase(IClock clock) : IProgressDatabase
{
    private State _state = new();
    private bool _open;

    /// <inheritdoc />
    public IProgressTransaction Begin()
    {
        if (_open)
        {
            throw new StorageException(StorageKeys.TransactionOpen);
        }

        _open = true;
        return new Transaction(this, _state.Clone(), clock);
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class State
    {
        public long NextProfile = 1;
        public long NextSession = 1;
        public long NextAttempt = 1;
        public Dictionary<long, StoredProfile> Profiles = [];
        public Dictionary<long, StoredSession> Sessions = [];
        public List<StoredAttempt> Attempts = [];
        public Dictionary<(long Profile, string Item), ItemProgress> Items = [];
        public Dictionary<(long Profile, string Item, string Kind), CardState> Cards = [];
        public Dictionary<(long Profile, PauseKind Kind), int[]> Pauses = [];

        public State Clone() => new()
        {
            NextProfile = NextProfile,
            NextSession = NextSession,
            NextAttempt = NextAttempt,
            Profiles = new(Profiles),
            Sessions = new(Sessions),
            Attempts = [.. Attempts],
            Items = new(Items),
            Cards = new(Cards),
            Pauses = new(Pauses),
        };
    }

    private sealed class Transaction(InMemoryProgressDatabase owner, State s, IClock clock) : IProgressTransaction, IProfileRepository, ISessionRepository,
        IAttemptRepository, IItemStateRepository, ICardRepository, IPauseRepository
    {
        private bool _closed;

        public IProfileRepository Profiles => this;

        public ISessionRepository Sessions => this;

        public IAttemptRepository Attempts => this;

        public IItemStateRepository Items => this;

        public ICardRepository Cards => this;

        public IPauseRepository Pauses => this;

        public void Commit()
        {
            if (_closed)
            {
                throw new StorageException(StorageKeys.Failed);
            }

            owner._state = s;
            _closed = true;
        }

        public void Dispose()
        {
            owner._open = false;
            _closed = true;
        }

        private static StorageException Constraint() => new(StorageKeys.Constraint);

        private void RequireProfile(long profileId)
        {
            if (!s.Profiles.ContainsKey(profileId))
            {
                throw Constraint();
            }
        }

        // ---- profiles ----

        long IProfileRepository.Create(NewProfile p)
        {
            long id = s.NextProfile++;
            s.Profiles[id] = new StoredProfile(id, p.DisplayName, p.AvatarKey, p.TeachStyle, p.PrintStyle, p.PackId, clock.UtcNow);
            return id;
        }

        StoredProfile? IProfileRepository.Get(long profileId) => s.Profiles.GetValueOrDefault(profileId);

        StoredProfile? IProfileRepository.FirstOrDefault() => s.Profiles.Values.OrderBy(p => p.Id).FirstOrDefault();

        // ---- sessions ----

        long ISessionRepository.Start(long profileId, NewSession n)
        {
            RequireProfile(profileId);
            long id = s.NextSession++;
            s.Sessions[id] = new StoredSession(id, profileId, n.Kind, n.LocalDate, clock.UtcNow, null, null);
            return id;
        }

        void ISessionRepository.End(long sessionId, string endReason, int? activeMs)
        {
            if (!s.Sessions.TryGetValue(sessionId, out StoredSession? session))
            {
                throw new StorageException($"Session {sessionId} does not exist.");
            }

            s.Sessions[sessionId] = session with { EndedAt = clock.UtcNow, EndReason = endReason };
        }

        StoredSession? ISessionRepository.Get(long sessionId) => s.Sessions.GetValueOrDefault(sessionId);

        int ISessionRepository.CountOnDate(long profileId, DateOnly date) => s.Sessions.Values.Count(x => x.ProfileId == profileId && x.LocalDate == date);

        // ---- attempts ----

        long IAttemptRepository.Insert(long profileId, long sessionId, StoredAttemptRecord attempt)
        {
            RequireProfile(profileId);
            if (!s.Sessions.ContainsKey(sessionId))
            {
                throw Constraint();
            }

            long id = s.NextAttempt++;
            s.Attempts.Add(new StoredAttempt(id, profileId, sessionId, clock.UtcNow, attempt));
            return id;
        }

        StoredAttempt? IAttemptRepository.Get(long attemptId) => s.Attempts.FirstOrDefault(a => a.Id == attemptId);

        IReadOnlyList<StoredAttempt> IAttemptRepository.History(long profileId, ItemId item) =>
            [.. s.Attempts.Where(a => a.ProfileId == profileId && a.Record.Facts.Item == item).OrderBy(a => a.Id)];

        int IAttemptRepository.Count(long profileId) => s.Attempts.Count(a => a.ProfileId == profileId);

        IReadOnlyList<AttemptOutcome> IAttemptRepository.RecentOutcomes(long profileId, int count) =>
            [.. s.Attempts
                .Where(a => a.ProfileId == profileId && !a.Record.Facts.MeasurementOnly && a.Record.Facts.Outcome != AttemptOutcome.NotApplicable)
                .OrderByDescending(a => a.Id)
                .Take(Math.Max(count, 0))
                .Reverse()
                .Select(a => a.Record.Facts.Outcome)];

        // ---- item_state ----

        ItemProgress? IItemStateRepository.Get(long profileId, ItemId item) => s.Items.GetValueOrDefault((profileId, item.Value));

        void IItemStateRepository.Save(long profileId, ItemProgress progress)
        {
            RequireProfile(profileId);
            s.Items[(profileId, progress.Item.Value)] = progress;
        }

        IReadOnlyList<ItemProgress> IItemStateRepository.All(long profileId) =>
            [.. s.Items.Where(kv => kv.Key.Profile == profileId).Select(kv => kv.Value).OrderBy(i => i.Item.Value, StringComparer.Ordinal)];

        // ---- card_state ----

        CardState? ICardRepository.Get(long profileId, ItemId item, CardKind kind) => s.Cards.GetValueOrDefault((profileId, item.Value, kind.ToStorageString()));

        void ICardRepository.Save(long profileId, CardState card)
        {
            if (!s.Items.ContainsKey((profileId, card.Item.Value)))
            {
                throw Constraint();
            }

            s.Cards[(profileId, card.Item.Value, card.Kind.ToStorageString())] = card;
        }

        IReadOnlyList<CardState> ICardRepository.Due(long profileId, DateOnly date) =>
            [.. CardsOf(profileId).Where(c => c.DueOn <= date).OrderBy(c => c.DueOn).ThenBy(c => c.Item.Value, StringComparer.Ordinal).ThenBy(c => c.Kind.ToStorageString(), StringComparer.Ordinal)];

        IReadOnlyList<CardState> ICardRepository.All(long profileId) =>
            [.. CardsOf(profileId).OrderBy(c => c.Item.Value, StringComparer.Ordinal).ThenBy(c => c.Kind.ToStorageString(), StringComparer.Ordinal)];

        private IEnumerable<CardState> CardsOf(long profileId) => s.Cards.Where(kv => kv.Key.Profile == profileId).Select(kv => kv.Value);

        // ---- pause_stats ----

        PauseLedger IPauseRepository.Load(long profileId, PauseLedgerConfig config)
        {
            PauseLedger ledger = PauseLedger.Create(config);
            foreach (PauseKind kind in Enum.GetValues<PauseKind>())
            {
                if (s.Pauses.TryGetValue((profileId, kind), out int[]? samples))
                {
                    ledger = ledger.Restore(kind, samples);
                }
            }

            return ledger;
        }

        void IPauseRepository.Save(long profileId, PauseLedger ledger, DateOnly updatedOn)
        {
            RequireProfile(profileId);
            foreach (PauseKind kind in Enum.GetValues<PauseKind>())
            {
                ImmutableArray<int> samples = ledger.Samples(kind);
                if (samples.IsEmpty)
                {
                    s.Pauses.Remove((profileId, kind));
                }
                else
                {
                    s.Pauses[(profileId, kind)] = samples.ToArray();
                }
            }
        }
    }
}
