using System.Reflection;
using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Learner.Tests;

/// <summary>Общее для тестов статусов T1.20: сборка попыток и входов, снимки конфигурации.</summary>
internal static class StatusTestSupport
{
    private static readonly DateOnly Origin = new(2026, 3, 1);
    private static readonly Lazy<ConfigSnapshot> Real = new(LeitnerTestSupport.RealSnapshot);

    public static ConfigSnapshot RealSnapshotCached() => Real.Value;

    public static ConfigSnapshot With(string key, string rawJson) =>
        RealSnapshotCached().Overlay(new Dictionary<string, string> { [key] = rawJson });

    public static StatusRules Rules(ConfigSnapshot? snapshot = null) =>
        new(StatusConfig.FromSnapshot(snapshot ?? RealSnapshotCached()));

    /// <summary>Все ключи <see cref="StatusConfig.Keys"/> и <c>processErrorsHard</c>.</summary>
    public static readonly IReadOnlyList<string> AllKeysList =
    [
        .. typeof(StatusConfig.Keys).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(f => f.IsLiteral && f.Name != nameof(StatusConfig.Keys.Prefix))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Distinct(),
        ConfigKeys.ProcessErrorsHard,
    ];

    /// <summary>Попытка; по умолчанию — верная по памяти на L1, форма 0,9; сессия = день.</summary>
    public static StatusAttempt At(
        long id,
        int day,
        SupportLevel level = SupportLevel.L1,
        AttemptMode mode = AttemptMode.Memory,
        AttemptOutcome outcome = AttemptOutcome.Correct,
        double? form = 0.9,
        StopErrorKind stop = StopErrorKind.None,
        bool? processOk = null,
        long? session = null,
        bool noSession = false,
        int? interval = null,
        LetterContext? context = null,
        bool phraseStart = false,
        string? pair = null,
        bool allGraphemes = false,
        int extraLifts = 0) =>
        new()
        {
            Id = id,
            Date = Origin.AddDays(day),
            Session = noSession ? null : session ?? day,
            HeadReviewIntervalDays = interval,
            Level = level,
            Mode = mode,
            Outcome = outcome,
            Form = form,
            Stop = stop,
            ProcessOk = processOk,
            Context = context ?? (mode == AttemptMode.Dictation ? LetterContext.WordInner : null),
            PhraseStart = phraseStart,
            Pair = pair,
            AllGraphemesCorrect = allGraphemes,
            ExtraLifts = extraLifts,
        };

    public static LetterStatusInput Letter(
        IReadOnlyList<StatusAttempt> attempts,
        MasteryStatus current = MasteryStatus.Locked,
        bool demo = true,
        bool copy = true,
        int box = 1,
        int contexts = 0,
        long? cutoff = null,
        long? lastProcessed = null,
        long? stableSince = null,
        bool historyComplete = true)
    {
        // Без явных значений вся переданная история — новая: обработано всё до первой попытки; «устойчива» наступила до неё.
        if (lastProcessed is null && current > MasteryStatus.Learning)
        {
            lastProcessed = (attempts.Count > 0 ? attempts[0].Id : 1) - 1;
        }

        if (stableSince is null && current >= MasteryStatus.Stable)
        {
            stableSince = long.MinValue;
        }

        return new(current, attempts, demo, copy, box, contexts, historyComplete, cutoff, lastProcessed, stableSince);
    }

    /// <summary>Три верных по памяти в 3 днях, один — диктант; форма третьей настраивается.</summary>
    public static List<StatusAttempt> MasteredSet(double? formOfThird = 0.9) =>
        [At(1, 0), At(2, 1, mode: AttemptMode.Dictation), At(3, 2, form: formOfThird)];

    /// <summary>
    /// «Освоена» + верный L0 через <paramref name="gapDays"/> дней после предыдущей попытки. Окно «устойчива» — 10 учтённых попыток,
    /// поэтому впереди шесть чистых «медленных» попыток предыстории (Id от −5 до 0, до тройки верных: на «освоена» не влияют).
    /// </summary>
    public static List<StatusAttempt> StableSet(int gapDays) =>
        [.. Enumerable.Range(-5, 6).Select(i => At(i, 0, outcome: AttemptOutcome.Slow)), .. MasteredSet(), At(4, 2 + gapDays, SupportLevel.L0, interval: gapDays)];

    /// <summary>Вход в «устойчива» (id 4), затем спринты на L0 в разных занятиях (форма и процесс последнего настраиваются).</summary>
    public static List<StatusAttempt> AutomatedSet(int sprints, double formOfLast, bool processOkOfLast)
    {
        var set = StableSet(8);
        for (int i = 0; i < sprints; i++)
        {
            bool last = i == sprints - 1;
            set.Add(At(5 + i, 11 + i, SupportLevel.L0, AttemptMode.Sprint, form: last ? formOfLast : 0.9, processOk: last ? processOkOfLast : true));
        }

        return set;
    }

    /// <summary>Перенумеровывает <see cref="StatusAttempt.Id"/> по порядку в списке (после вставок).</summary>
    public static void Reindex(List<StatusAttempt> set)
    {
        for (int i = 0; i < set.Count; i++)
        {
            set[i] = set[i] with { Id = i + 1 };
        }
    }
}
