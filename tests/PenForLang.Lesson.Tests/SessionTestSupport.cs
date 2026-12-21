using System.Text.Json;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Session;

namespace PenForLang.Lesson.Tests;

internal static class SessionTestSupport
{
    public static readonly StyleId Style = new("zaner-bloser");
    public static readonly DateOnly Today = new(2026, 3, 10);

    public static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PenForLang.sln not found above the test binaries.");
    }

    public static ConfigSnapshot RealSnapshot()
    {
        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "content", "config"), "*.json"))
        {
            source.Add("config/" + Path.GetFileName(file), File.ReadAllText(file));
        }

        return ConfigLoader.Load(source);
    }

    public static SessionPlanConfig Config() => SessionPlanConfig.FromSnapshot(RealSnapshot());

    public static PlanWord Word(string id, string? translation = "x", params string[] themes) =>
        new(id, id, themes.Length == 0 ? ["misc"] : themes, translation);

    public static PlanningInput Input(
        PlanKnowledge? knowledge = null,
        IReadOnlyList<PlanWord>? words = null,
        IReadOnlyList<PlanPhrase>? phrases = null,
        IReadOnlyList<string>? order = null,
        ulong seed = 1) => new()
        {
            Date = Today,
            Seed = seed,
            Style = Style,
            Handedness = Handedness.Right,
            LetterOrder = order ?? ["a", "b", "c"],
            Words = words ?? [],
            Phrases = phrases ?? [],
            Knowledge = knowledge ?? PlanKnowledge.Empty,
        };

    public static Dictionary<string, LetterKnowledge> Letters(DateOnly? firstOn, params string[] letters) =>
        LettersWith(MasteryStatus.Familiar, firstOn, letters);

    public static Dictionary<string, LetterKnowledge> LettersWith(MasteryStatus status, DateOnly? firstOn, params string[] letters) =>
        letters.ToDictionary(l => l, _ => new LetterKnowledge(status, SupportLevel.L2, firstOn));

    public static string Json(SessionPlan plan) => JsonSerializer.Serialize(plan, LessonJsonContext.Default.SessionPlan);

    public static (IReadOnlyList<PlanWord> Words, IReadOnlyList<PlanPhrase> Phrases, IReadOnlyList<string> Order) RealPack()
    {
        string pack = Path.Combine(RepoRoot(), "content", "packs", "core-en-ru");
        using JsonDocument words = JsonDocument.Parse(File.ReadAllText(Path.Combine(pack, "words", "block-01.json")));
        var list = new List<PlanWord>();
        foreach (JsonElement w in words.RootElement.GetProperty("words").EnumerateArray())
        {
            list.Add(new PlanWord(
                w.GetProperty("id").GetString()!,
                w.GetProperty("text").GetString()!,
                [.. w.GetProperty("themes").EnumerateArray().Select(t => t.GetString()!)],
                w.GetProperty("translation").GetProperty("ru").GetString()));
        }

        using JsonDocument phrases = JsonDocument.Parse(File.ReadAllText(Path.Combine(pack, "phrases.json")));
        var ps = phrases.RootElement.GetProperty("phrases").EnumerateArray()
            .Select(p => new PlanPhrase(p.GetProperty("id").GetString()!, p.GetProperty("en").GetString()!)).ToList();

        using JsonDocument blocks = JsonDocument.Parse(File.ReadAllText(Path.Combine(pack, "blocks.json")));
        string[] order = [.. blocks.RootElement.GetProperty("blocks")[0].GetProperty("letters").EnumerateArray().Select(l => l.GetProperty("char").GetString()!)];
        return (list, ps, order);
    }

    public static CardState Card(CardKind kind, string item, DateOnly due) =>
        new(new ItemId(item), kind, 1, due, false, 0, null, null);

    public static string LetterId(string letter) => $"letter/{Style.Value}/{letter}";
}
