using System.Text.Json;
using PenForLang.Application.Lesson;
using PenForLang.Application.Storage;
using PenForLang.Assessment;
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
using PenForLang.Testing.Exercises;

namespace PenForLang.Infrastructure.Tests;

/// <summary>
/// Сквозной тест этапа 5: занятия блока 1 подряд на последовательных днях — настоящие пакет, конфигурация, стиль и оценщик,
/// синтетическое перо, FakeClock. Одни и те же занятия гоняются в трёх режимах: А — SQLite без перезапуска, Б — SQLite с переоткрытием
/// между занятиями, Э — эталон (<see cref="InMemoryProgressDatabase"/>: состояние живёт только в памяти, планировщик читает из памяти).
/// Б обязано совпасть с Э: расхождение значит, что запись в базу потеряла часть состояния. Что сравнение это действительно ловит,
/// доказывают «мутационные» тесты: декоратор молча не сохраняет часть состояния, и <see cref="Compare"/> обязан вернуть различия.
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
        IReadOnlyList<string> Pauses,
        IReadOnlyList<(string Key, string? Detail)> Log);

    private enum Store
    {
        /// <summary>SQLite, одно соединение на весь прогон (А).</summary>
        SqliteContinuous,

        /// <summary>SQLite, база закрывается и открывается между занятиями (Б).</summary>
        SqliteRestarted,

        /// <summary>Эталон в памяти (Э).</summary>
        Memory,
    }

    // Прогоны общие для тестов класса: каждый занимает несколько секунд.
    private static readonly Lazy<Task<RunResult>> Reference = new(() => RunAsync(Store.Memory));
    private static readonly Lazy<Task<RunResult>> Restarted = new(() => RunAsync(Store.SqliteRestarted));
    private static readonly Lazy<Task<RunResult>> Continuous = new(() => RunAsync(Store.SqliteContinuous));

    /// <summary>
    /// Сравнение итогов двух прогонов: пустой список — совпали. Каждая строка начинается с области расхождения
    /// (<c>tasks</c>, <c>items</c>, <c>cards</c>, <c>attempts</c>, <c>outcomes</c>, <c>pauses</c>, <c>summary</c>, <c>log</c>).
    /// </summary>
    private static List<string> Compare(RunResult expected, RunResult actual)
    {
        var diffs = new List<string>();
        void Seq(string area, IEnumerable<string> e, IEnumerable<string> a)
        {
            string[] x = [.. e];
            string[] y = [.. a];
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                string l = i < x.Length ? x[i] : "<none>";
                string r = i < y.Length ? y[i] : "<none>";
                if (l != r)
                {
                    diffs.Add($"{area}[{i}]: expected '{l}' but was '{r}'");
                }
            }
        }

        Seq("tasks", expected.Days.SelectMany((d, i) => d.Tasks.Select(t => $"day{i} {t}")), actual.Days.SelectMany((d, i) => d.Tasks.Select(t => $"day{i} {t}")));
        Seq("items", expected.Items, actual.Items);
        Seq("cards", expected.Cards, actual.Cards);
        Seq("outcomes", expected.Outcomes, actual.Outcomes);
        Seq("pauses", expected.Pauses, actual.Pauses);
        Seq("summary", expected.Days.Select(d => $"{d.Summary.TasksRun}/{d.Summary.AttemptsRecorded}/{d.Summary.EndReason}/{d.Summary.ErrorKey}/{d.Summary.FactsFailedCount}"),
            actual.Days.Select(d => $"{d.Summary.TasksRun}/{d.Summary.AttemptsRecorded}/{d.Summary.EndReason}/{d.Summary.ErrorKey}/{d.Summary.FactsFailedCount}"));
        Seq("log", expected.Log.Select(e => e.Key), actual.Log.Select(e => e.Key));
        if (expected.Attempts != actual.Attempts)
        {
            diffs.Add($"attempts: expected {expected.Attempts} but was {actual.Attempts}");
        }

        return diffs;
    }

    [Fact]
    public async Task Run_on_sqlite_with_restarts_equals_the_in_memory_reference()
    {
        RunResult reference = await Reference.Value;
        RunResult restarted = await Restarted.Value;

        Assert.Empty(Compare(reference, restarted));
        AssertAndReport(restarted);
    }

    [Fact]
    public async Task Run_on_sqlite_without_restarts_equals_the_run_with_restarts()
    {
        RunResult continuous = await Continuous.Value;
        RunResult restarted = await Restarted.Value;

        Assert.Empty(Compare(continuous, restarted));
    }

    /// <summary>Эталонный прогон осмысленный: сравнение с пустым или вырожденным состоянием ничего бы не доказало.</summary>
    [Fact]
    public async Task Reference_run_is_not_degenerate()
    {
        RunResult reference = await Reference.Value;

        Assert.True(reference.Attempts > 50, $"attempts={reference.Attempts}");
        Assert.True(reference.Items.Count > 5);
        Assert.NotEmpty(reference.Pauses);
        Assert.All(reference.Days, d => Assert.Equal("completed", d.Summary.EndReason));
    }

    /// <summary>Мутации: декоратор молча не сохраняет часть состояния; сравнение с эталоном обязано это заметить.</summary>
    [Theory]
    [InlineData(Mutation.DropPauses, "pauses")]
    [InlineData(Mutation.DropMeaningCards, "cards")]
    [InlineData(Mutation.KeepOnlyFirstItemRow, "items")]
    public async Task Compare_detects_state_that_the_database_silently_did_not_keep(Mutation mutation, string area)
    {
        RunResult reference = await Reference.Value;
        RunResult mutated = await RunAsync(Store.SqliteRestarted, db => new SilentlyLossyDatabase(db, mutation));

        List<string> diffs = Compare(reference, mutated);

        Assert.Contains(diffs, d => d.StartsWith(area + "[", StringComparison.Ordinal));
        _output.WriteLine($"{mutation}: {diffs.Count} differences, first: {diffs[0]}");
    }

    private void AssertAndReport(RunResult restarted)
    {
        // Смысл прогона.
        Assert.All(restarted.Days, d =>
        {
            Assert.Equal("completed", d.Summary.EndReason);
            Assert.NotEmpty(d.Summary.MissingAssets);
        });
        Assert.DoesNotContain(restarted.Log, e => e.Key == "lesson.save.failed");
        Assert.Empty(restarted.Log);
        Assert.All(restarted.Days, d => Assert.Equal(0, d.Summary.FactsFailedCount));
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

    private static async Task<RunResult> RunAsync(Store store, Func<IProgressDatabase, IProgressDatabase>? decorate = null)
    {
        using var file = new TempDb();
        FakeClock clock = Support.Clock();
        ConfigSnapshot config = ConfigLoader.Load(Content.Value);
        PackLoadResult load = PackLoader.Load(Content.Value, "packs/core-en-ru");
        ContentPack pack = load.Pack ?? throw new InvalidOperationException(string.Join("; ", load.Errors));
        StylePack style = StyleLoader.LoadOrThrow(Content.Value, "styles/zaner-bloser");
        ScoringConfig scoring = ScoringConfigLoader.Load(Content.Value);
        var gateway = new EvaluatorGateway(style, new LetterEvaluator(scoring), new WordEvaluator(scoring), ErrorCatalog.Parse(File.ReadAllText(Path.Combine(Support.RepoRoot(), "content", "config", "errors.json"))));
        var host = new SyntheticPenHost(style);
        var log = new ListLessonLog();
        PauseLedgerConfig pauseConfig = PauseLedgerConfig.FromSnapshot(config);

        IProgressDatabase raw = store == Store.Memory ? new InMemoryProgressDatabase(clock) : Support.Open(file, clock);
        IProgressDatabase db = decorate?.Invoke(raw) ?? raw;
        long profileId;
        using (IProgressTransaction tx = db.Begin())
        {
            profileId = Support.NewProfile(tx);
            tx.Commit();
        }

        var days = new List<DayResult>();
        for (int day = 0; day < Days; day++)
        {
            if (store == Store.SqliteRestarted && day > 0)
            {
                db.Dispose();
                raw = Support.Open(file, clock);
                db = decorate?.Invoke(raw) ?? raw;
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
        string[] pauses;
        using (IProgressTransaction tx = raw.Begin())
        {
            items = [.. tx.Items.All(profileId).OrderBy(i => i.Item.ToString(), StringComparer.Ordinal).Select(i => $"{i.Item} {JsonSerializer.Serialize(i)}")];
            cards = [.. tx.Cards.All(profileId).OrderBy(c => c.Item.ToString(), StringComparer.Ordinal).ThenBy(c => c.Kind)
                .Select(c => $"{c.Item}|{c.Kind}|box={c.Box}|due={c.DueOn:yyyy-MM-dd}|{JsonSerializer.Serialize(c)}")];
            attempts = tx.Attempts.Count(profileId);
            outcomes = [.. tx.Items.All(profileId).SelectMany(i => tx.Attempts.History(profileId, i.Item))
                .GroupBy(a => $"{a.Record.Facts.Card}/{a.Record.Facts.Outcome}")
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}")];
            PauseLedger ledger = tx.Pauses.Load(profileId, pauseConfig);
            pauses = [.. Enum.GetValues<PauseKind>().Select(k => $"{k}:{string.Join(',', ledger.Samples(k))}")];
        }

        db.Dispose();
        return new RunResult(days, items, cards, attempts, outcomes, pauses, log.Entries);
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

/// <summary>Какую часть состояния база молча «забывает» (для проверки, что сравнение с эталоном это ловит).</summary>
public enum Mutation
{
    /// <summary>Статистика пауз не сохраняется.</summary>
    DropPauses,

    /// <summary>Карточки значения слов не сохраняются.</summary>
    DropMeaningCards,

    /// <summary>Строка <c>item_state</c> пишется один раз, дальнейшие обновления (статус, опора, дата) теряются.</summary>
    KeepOnlyFirstItemRow,
}

/// <summary>Декоратор над настоящей базой: выбранная запись проходит без ошибки, но ничего не сохраняет.</summary>
internal sealed class SilentlyLossyDatabase(IProgressDatabase inner, Mutation mutation) : IProgressDatabase
{
    public IProgressTransaction Begin() => new Tx(inner.Begin(), mutation);

    public void Dispose() => inner.Dispose();

    private sealed class Tx(IProgressTransaction tx, Mutation mutation) : IProgressTransaction
    {
        public IProfileRepository Profiles => tx.Profiles;

        public ISessionRepository Sessions => tx.Sessions;

        public IAttemptRepository Attempts => tx.Attempts;

        public IItemStateRepository Items => mutation == Mutation.KeepOnlyFirstItemRow ? new LossyItems(tx.Items) : tx.Items;

        public ICardRepository Cards => mutation == Mutation.DropMeaningCards ? new LossyCards(tx.Cards) : tx.Cards;

        public IPauseRepository Pauses => mutation == Mutation.DropPauses ? new LossyPauses(tx.Pauses) : tx.Pauses;

        public void Commit() => tx.Commit();

        public void Dispose() => tx.Dispose();
    }

    private sealed class LossyItems(IItemStateRepository r) : IItemStateRepository
    {
        public ItemProgress? Get(long profileId, ItemId item) => r.Get(profileId, item);

        public void Save(long profileId, ItemProgress progress)
        {
            if (r.Get(profileId, progress.Item) is null)
            {
                r.Save(profileId, progress);
            }
        }

        public IReadOnlyList<ItemProgress> All(long profileId) => r.All(profileId);
    }

    private sealed class LossyCards(ICardRepository r) : ICardRepository
    {
        public CardState? Get(long profileId, ItemId item, CardKind kind) => r.Get(profileId, item, kind);

        public void Save(long profileId, CardState card)
        {
            if (card.Kind != CardKind.RecallMeaningWord)
            {
                r.Save(profileId, card);
            }
        }

        public IReadOnlyList<CardState> Due(long profileId, DateOnly date) => r.Due(profileId, date);

        public IReadOnlyList<CardState> All(long profileId) => r.All(profileId);
    }

    private sealed class LossyPauses(IPauseRepository r) : IPauseRepository
    {
        public PauseLedger Load(long profileId, PauseLedgerConfig config) => r.Load(profileId, config);

        public void Save(long profileId, PauseLedger ledger, DateOnly updatedOn)
        {
        }
    }
}
