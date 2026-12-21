using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Learner.Tests;

/// <summary>Общее для тестов Leitner: настоящая конфигурация репозитория и сборка фактов попытки.</summary>
internal static class LeitnerTestSupport
{
    public static readonly DateOnly Today = new(2026, 3, 10);
    public static readonly ItemId Item = new("letter/zaner-bloser/a");

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PenForLang.sln not found above the test binaries.");
    }

    /// <summary>Снимок настоящих файлов <c>content/config</c>.</summary>
    public static ConfigSnapshot RealSnapshot()
    {
        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "content", "config"), "*.json"))
        {
            source.Add("config/" + Path.GetFileName(file), File.ReadAllText(file));
        }

        return ConfigLoader.Load(source);
    }

    public static Leitner Create(ConfigSnapshot? snapshot = null)
    {
        snapshot ??= RealSnapshot();
        return new Leitner(LeitnerConfig.FromSnapshot(snapshot), OutcomeClassifier.FromSnapshot(snapshot));
    }

    public static CardState Card(int box, CardKind kind = CardKind.WriteSoundCursive, bool trap = false, DateOnly? due = null) =>
        new(Item, kind, box, due ?? Today, trap, 0, null, null);

    public static AttemptFacts Facts(
        AttemptOutcome outcome = AttemptOutcome.Correct,
        AxisOutcome selection = AxisOutcome.Ok,
        AxisOutcome execution = AxisOutcome.Ok,
        CardKind kind = CardKind.WriteSoundCursive,
        bool? processOk = null,
        bool hint = false,
        bool gaveUp = false,
        bool measurementOnly = false,
        bool isImplicit = false,
        Confidence confidence = Confidence.High) =>
        new()
        {
            Item = Item,
            Card = kind,
            ExerciseCode = "E07",
            Level = SupportLevel.L1,
            LocalDate = Today,
            Outcome = outcome,
            Selection = selection,
            Execution = execution,
            Confidence = confidence,
            ProcessOk = processOk,
            HintUsed = hint,
            GaveUp = gaveUp,
            MeasurementOnly = measurementOnly,
            Implicit = isImplicit,
        };

    /// <summary>Снимок с заменённым значением (строгое переопределение: ключ обязан существовать).</summary>
    public static ConfigSnapshot With(string key, string rawJson) =>
        RealSnapshot().Overlay(new Dictionary<string, string> { [key] = rawJson });
}
