using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;

namespace PenForLang.Infrastructure.Tests;

/// <summary>Доступ драйвера обучения к состоянию: одна реализация — база, другая — словари в памяти.</summary>
internal interface IStateAccess
{
    ItemProgress? Item(ItemId item);

    void Put(ItemProgress progress);

    CardState? Card(ItemId item, CardKind kind);

    void Put(CardState card);

    long AddAttempt(StoredAttemptRecord attempt);

    IReadOnlyList<StoredAttempt> History(ItemId item);

    PauseLedger Pauses { get; set; }
}

/// <summary>Состояние в памяти: эталон «без базы». Номера попыток — 1, 2, 3… как у INTEGER PRIMARY KEY.</summary>
internal sealed class MemoryState(PauseLedgerConfig pauseConfig, long sessionId) : IStateAccess
{
    private readonly Dictionary<ItemId, ItemProgress> _items = [];
    private readonly Dictionary<(ItemId, CardKind), CardState> _cards = [];
    private readonly List<StoredAttempt> _attempts = [];

    public PauseLedger Pauses { get; set; } = PauseLedger.Create(pauseConfig);

    public IReadOnlyCollection<ItemProgress> Items => _items.Values;

    public IReadOnlyCollection<CardState> Cards => _cards.Values;

    public ItemProgress? Item(ItemId item) => _items.GetValueOrDefault(item);

    public void Put(ItemProgress progress) => _items[progress.Item] = progress;

    public CardState? Card(ItemId item, CardKind kind) => _cards.GetValueOrDefault((item, kind));

    public void Put(CardState card) => _cards[(card.Item, card.Kind)] = card;

    public long AddAttempt(StoredAttemptRecord attempt)
    {
        long id = _attempts.Count + 1;
        _attempts.Add(new StoredAttempt(id, 1, sessionId, default, attempt));
        return id;
    }

    public IReadOnlyList<StoredAttempt> History(ItemId item) => [.. _attempts.Where(a => a.Record.Facts.Item == item)];

    /// <summary>Номер занятия в памяти задаётся снаружи: у базы он приходит из <c>sessions</c>.</summary>
    public void StartSession(long id) => sessionId = id;
}

internal sealed class DbState(IProgressTransaction tx, long profileId, long sessionId, PauseLedgerConfig pauseConfig) : IStateAccess
{
    public PauseLedger Pauses { get; set; } = tx.Pauses.Load(profileId, pauseConfig);

    public ItemProgress? Item(ItemId item) => tx.Items.Get(profileId, item);

    public void Put(ItemProgress progress) => tx.Items.Save(profileId, progress);

    public CardState? Card(ItemId item, CardKind kind) => tx.Cards.Get(profileId, item, kind);

    public void Put(CardState card) => tx.Cards.Save(profileId, card);

    public long AddAttempt(StoredAttemptRecord attempt) => tx.Attempts.Insert(profileId, sessionId, attempt);

    public IReadOnlyList<StoredAttempt> History(ItemId item) => tx.Attempts.History(profileId, item);
}

/// <summary>Попытка сценария: что сделал ребёнок. Уровень опоры берётся из состояния элемента.</summary>
internal sealed record Script(ItemId Item, DateOnly Date, AttemptOutcome Outcome, bool ProcessOk, double Form, int[] Pauses, AttemptMode Mode = AttemptMode.Memory, bool Hint = false);

/// <summary>
/// Правила обучения, собранные так, как их соберёт приложение: Leitner → статус → опора → паузы. Один и тот же код гоняет и базу, и память;
/// сравнение результатов проверяет, что хранилище ничего не теряет и не меняет.
/// </summary>
internal sealed class LearningDriver
{
    private readonly Leitner _leitner;
    private readonly StatusRules _status;
    private readonly SupportRules _support;
    private readonly DateTimeOffset _now;

    public LearningDriver(PenForLang.Core.Config.ConfigSnapshot snapshot, DateTimeOffset now)
    {
        _leitner = new Leitner(LeitnerConfig.FromSnapshot(snapshot), OutcomeClassifier.FromSnapshot(snapshot));
        _status = new StatusRules(StatusConfig.FromSnapshot(snapshot));
        _support = new SupportRules(SupportConfig.FromSnapshot(snapshot));
        _now = now;
    }

    public static PauseLedgerConfig PauseConfig(PenForLang.Core.Config.ConfigSnapshot snapshot) => PauseLedgerConfig.FromSnapshot(snapshot);

    public void Record(IStateAccess state, Script script)
    {
        ItemProgress progress = state.Item(script.Item) ?? NewProgress(script);
        SupportLevel level = progress.Support.Level;
        StoredAttemptRecord record = EndToEndSupport.Attempt(script, level);
        long attemptId = state.AddAttempt(record);

        // Карточка: строка item_state должна быть до карточки (внешний ключ), поэтому сначала сохраняем элемент.
        state.Put(progress);
        CardState card = state.Card(script.Item, CardKind.WriteSoundCursive) ?? CardState.New(script.Item, CardKind.WriteSoundCursive, script.Date);
        CardTransition transition = _leitner.Apply(card, record.Facts);

        IReadOnlyList<StatusAttempt> history = [.. state.History(script.Item).Select(a => a.ToStatusAttempt())];
        int contexts = history.Select(a => a.Context).Where(c => c is not null).Distinct().Count();
        StatusDecision decision = _status.EvaluateLetter(new LetterStatusInput(
            progress.Status, history, progress.DemoShown, progress.CopyDone, transition.State.Box, contexts, true,
            progress.HistoryCutoffId, progress.LastProcessedAttemptId, progress.StableSinceAttemptId));

        string statusKey = decision.Status < MasteryStatus.Learning ? "learning" : decision.Status.ToString().ToLowerInvariant();
        SupportDecision support = _support.Decide(
            progress.Support,
            new SupportAttempt(level, script.ProcessOk, script.Form, MeasurementOnly: false, HintUsed: script.Hint),
            statusKey, adaptive: true, stepsDownThisSession: 0);

        state.Put(transition.State);
        state.Put(progress with
        {
            Status = decision.Status,
            Support = support.State,
            FirstEncounterOn = progress.FirstEncounterOn ?? script.Date,
            LastSeen = script.Date,
            StatusChangedAt = decision.Status != progress.Status ? _now : progress.StatusChangedAt,
            HistoryCutoffId = decision.HistoryCutoffId,
            LastProcessedAttemptId = decision.LastProcessedAttemptId,
            StableSinceAttemptId = decision.StableSinceAttemptId,
        });
        state.Pauses = state.Pauses.Add(PauseKind.Letter, script.Pauses);
        _ = attemptId;
    }

    private static ItemProgress NewProgress(Script script) =>
        ItemProgress.New(script.Item, SupportLevel.L4) with { DemoShown = true, CopyDone = true };
}

internal static class EndToEndSupport
{
    public static StoredAttemptRecord Attempt(Script s, SupportLevel level) => Attempt(s.Item, s.Date, level, 0, s.Outcome, s.ProcessOk, s.Form, s.Mode, s.Hint);

    public static StoredAttemptRecord Attempt(ItemId item, DateOnly date, SupportLevel level, int seed) => Attempt(item, date, level, seed, AttemptOutcome.Correct, true, 0.9, AttemptMode.Memory, false);

    private static StoredAttemptRecord Attempt(ItemId item, DateOnly date, SupportLevel level, int seed, AttemptOutcome outcome, bool processOk, double form, AttemptMode mode, bool hint) => new(
        new AttemptFacts
        {
            Item = item,
            Card = CardKind.WriteSoundCursive,
            ExerciseCode = "E5",
            Level = level,
            LocalDate = date,
            Outcome = outcome,
            Selection = AxisOutcome.Ok,
            Execution = outcome == AttemptOutcome.Wrong ? AxisOutcome.Failed : AxisOutcome.Ok,
            Confidence = Confidence.High,
            LetterContext = mode == AttemptMode.Dictation ? LetterContext.WordInner : LetterContext.Isolated,
            ProcessOk = processOk,
            LatencyMs = 800 + seed,
            DurationMs = 2500 + seed,
            HintUsed = hint,
        },
        new AttemptStatusExtras { Mode = mode, Form = form });
}
