using System.Text.Json;
using PenForLang.Application.Lesson;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Curriculum.Pack;
using PenForLang.Evaluation;
using PenForLang.Evaluation.Config;
using PenForLang.Glyphs;
using PenForLang.Glyphs.Loading;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Testing;
using PenForLang.Testing.Evaluation;
using PenForLang.Testing.Exercises;

namespace PenForLang.Infrastructure.Tests;

/// <summary>
/// Сквозной тест этапа 5: занятия блока 1 подряд на последовательных днях — настоящие пакет, конфигурация, стиль и оценщик,
/// синтетическое перо, SQLite во временном файле, FakeClock. Два прогона на одинаковых входах: без перезапуска базы и с
/// перезапуском между каждыми занятиями; итоги обязаны совпасть (следующее занятие строится только от сохранённого).
/// </summary>
public class LessonEndToEndTests
{
    /// <summary>
    /// Дней в прогоне. Слова (E37) появляются в плане на третий день (минимум найден экспериментально); шесть дней добавляют диктант (E16),
    /// чтение (E14), фразы (E21) и «Не помню» (E39) и держат прогон в пределах нескольких секунд.
    /// </summary>
    private const int Days = 6;

    private static readonly Lazy<InMemoryContentSource> Content = new(LoadContent);

    private readonly ITestOutputHelper _output;

    public LessonEndToEndTests(ITestOutputHelper output) => _output = output;

    private sealed record DayResult(DateOnly Date, IReadOnlyList<string> Tasks, LessonSummary Summary);

    private sealed record RunResult(
        IReadOnlyList<DayResult> Days,
        IReadOnlyList<string> Items,
        IReadOnlyList<string> Cards,
        int Attempts,
        IReadOnlyList<string> Outcomes,
        IReadOnlyList<(string Key, string? Detail)> Log);

    [Fact]
    public async Task Run_with_database_restarts_between_lessons_equals_run_on_one_connection()
    {
        RunResult continuous = await RunAsync(restartBetweenLessons: false);
        RunResult restarted = await RunAsync(restartBetweenLessons: true);

        Assert.Equal(continuous.Days.Select(d => d.Tasks), restarted.Days.Select(d => d.Tasks));
        Assert.Equal(continuous.Items, restarted.Items);
        Assert.Equal(continuous.Cards, restarted.Cards);
        Assert.Equal(continuous.Attempts, restarted.Attempts);
        Assert.Equal(continuous.Outcomes, restarted.Outcomes);
        Assert.Equal(continuous.Days.Select(d => (d.Summary.TasksRun, d.Summary.AttemptsRecorded, d.Summary.EndReason)),
                     restarted.Days.Select(d => (d.Summary.TasksRun, d.Summary.AttemptsRecorded, d.Summary.EndReason)));

        // Смысл прогона.
        Assert.All(restarted.Days, d =>
        {
            Assert.Equal("completed", d.Summary.EndReason);
            Assert.NotEmpty(d.Summary.MissingAssets);
        });
        Assert.DoesNotContain(restarted.Log, e => e.Key == "lesson.save.failed");
        Assert.Empty(restarted.Log);
        Assert.Contains(restarted.Items, i => i.StartsWith("letter/zaner-bloser/a ", StringComparison.Ordinal));
        Assert.Contains(restarted.Cards, c => c.StartsWith("letter/zaner-bloser/a|WriteSoundCursive|", StringComparison.Ordinal));
        Assert.True(restarted.Items.Count(i => i.StartsWith("letter/", StringComparison.Ordinal)) >= 2);
        string word = restarted.Cards.First(c => c.StartsWith("word/", StringComparison.Ordinal) && c.Contains("|WriteWord|", StringComparison.Ordinal)).Split('|')[0];
        Assert.Contains(restarted.Cards, c => c.StartsWith(word + "|RecallMeaningWord|", StringComparison.Ordinal));
        Assert.Contains(restarted.Days.SelectMany(d => d.Tasks), t => t.StartsWith("E37 ", StringComparison.Ordinal));

        // E39: перо пишет слово, а не сдаётся — исход значения строится по доле верных графем и записывается (раньше такая попытка терялась).
        Assert.Contains(restarted.Days.SelectMany(d => d.Tasks), t => t.StartsWith("E39 ", StringComparison.Ordinal));
        Assert.Contains(restarted.Outcomes, o => o.StartsWith("RecallMeaningWord/Correct=", StringComparison.Ordinal));
        Assert.DoesNotContain(restarted.Outcomes, o => o.StartsWith("RecallMeaningWord/NotApplicable=", StringComparison.Ordinal));
        int[] meaningBoxes = [.. restarted.Cards.Where(c => c.Contains("|RecallMeaningWord|", StringComparison.Ordinal))
            .Select(c => int.Parse(c.Split('|')[2].Replace("box=", string.Empty, StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture))];
        _output.WriteLine("meaning cards by box: " + string.Join(", ", meaningBoxes.GroupBy(b => b).OrderBy(g => g.Key).Select(g => $"box{g.Key}={g.Count()}")));
        Assert.Contains(meaningBoxes, b => b > 1);   // карточки значения продвигаются, а не только опускаются

        int tasks = restarted.Days.Sum(d => d.Tasks.Count);
        foreach (string outcome in restarted.Outcomes)
        {
            _output.WriteLine("outcome " + outcome);
        }

        _output.WriteLine($"days={restarted.Days.Count}, tasks={tasks}, attempts={restarted.Attempts}, items={restarted.Items.Count}, cards={restarted.Cards.Count}");
        foreach (string item in restarted.Items)
        {
            _output.WriteLine("item " + item);
        }

        foreach (string card in restarted.Cards)
        {
            _output.WriteLine("card " + card);
        }

        foreach (DayResult d in restarted.Days)
        {
            _output.WriteLine($"{d.Date}: tasks={d.Tasks.Count} attempts={d.Summary.AttemptsRecorded} missing={d.Summary.MissingAssets.Count} codes={string.Join(',', d.Tasks.Select(t => t.Split(' ')[0]).Distinct())}");
        }

        foreach ((string key, string? detail) in restarted.Log)
        {
            _output.WriteLine($"log {key}: {detail}");
        }
    }

    private static async Task<RunResult> RunAsync(bool restartBetweenLessons)
    {
        using var file = new TempDb();
        FakeClock clock = Support.Clock();
        ConfigSnapshot config = ConfigLoader.Load(Content.Value);
        PackLoadResult load = PackLoader.Load(Content.Value, "packs/core-en-ru");
        ContentPack pack = load.Pack ?? throw new InvalidOperationException(string.Join("; ", load.Errors));
        StylePack style = StyleLoader.LoadOrThrow(Content.Value, "styles/zaner-bloser");
        ScoringConfig scoring = ScoringConfigLoader.Load(Content.Value);
        var gateway = new EvaluatorGateway(style, new LetterEvaluator(scoring), new WordEvaluator(scoring), ErrorCatalog.LoadFile(Path.Combine(Support.RepoRoot(), "content", "config", "errors.json")));
        var host = new SyntheticPenHost(style);
        var log = new ListLessonLog();

        SqliteProgressDatabase db = Support.Open(file, clock);
        long profileId;
        using (IProgressTransaction tx = db.Begin())
        {
            profileId = Support.NewProfile(tx);
            tx.Commit();
        }

        var days = new List<DayResult>();
        for (int day = 0; day < Days; day++)
        {
            if (restartBetweenLessons && day > 0)
            {
                db.Dispose();
                db = Support.Open(file, clock);
            }

            var service = new LessonService(db, clock, config, pack, Content.Value, gateway, new ImmediateExerciseDelay(clock), log);
            DateOnly date = Support.Day0.AddDays(day);
            LessonSession session = service.StartSession(profileId, date);
            var issued = new List<string>();
            while (session.NextTask() is { } task)
            {
                issued.Add($"{task.ExerciseCode} {task.Target.Kind}:{task.Target.Value} {task.Level} {task.Origin}");
                await session.RunTaskAsync(task, host, CancellationToken.None);
                Assert.True(issued.Count < 300, "the lesson does not terminate");
            }

            days.Add(new DayResult(date, issued, await session.FinishAsync("completed")));
        }

        string[] items;
        string[] cards;
        int attempts;
        string[] outcomes;
        using (IProgressTransaction tx = db.Begin())
        {
            items = [.. tx.Items.All(profileId).OrderBy(i => i.Item.ToString(), StringComparer.Ordinal).Select(i => $"{i.Item} {JsonSerializer.Serialize(i)}")];
            cards = [.. tx.Cards.All(profileId).OrderBy(c => c.Item.ToString(), StringComparer.Ordinal).ThenBy(c => c.Kind)
                .Select(c => $"{c.Item}|{c.Kind}|box={c.Box}|due={c.DueOn:yyyy-MM-dd}|{JsonSerializer.Serialize(c)}")];
            attempts = tx.Attempts.Count(profileId);
            outcomes = [.. tx.Items.All(profileId).SelectMany(i => tx.Attempts.History(profileId, i.Item))
                .GroupBy(a => $"{a.Record.Facts.Card}/{a.Record.Facts.Outcome}")
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}")];
        }

        db.Dispose();
        return new RunResult(days, items, cards, attempts, outcomes, log.Entries);
    }

    private static InMemoryContentSource LoadContent()
    {
        string root = Path.Combine(Support.RepoRoot(), "content");
        var source = new InMemoryContentSource();
        foreach (string dir in new[] { "config", "packs", "exercises", "audio", "styles" })
        {
            foreach (string file in Directory.GetFiles(Path.Combine(root, dir), "*", SearchOption.AllDirectories))
            {
                source.Add(Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllBytes(file));
            }
        }

        return source;
    }
}
