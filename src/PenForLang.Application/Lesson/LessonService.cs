using System.Buffers.Binary;
using System.Text.Json;
using PenForLang.Application.Assets;
using PenForLang.Application.Knowledge;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Curriculum.Pack;
using PenForLang.Learner;
using PenForLang.Lesson;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Session;

namespace PenForLang.Application.Lesson;

/// <summary>
/// Сервис занятия блока 1 без интерфейса (ARCHITECTURE.md §4.1–§4.3, §5): по состоянию из базы строит план, выдаёт задания,
/// запускает сценарии, оценивает попытки через порт <see cref="IAttemptEvaluator"/> и после <b>каждой</b> оценённой попытки одной транзакцией
/// обновляет знания (<see cref="KnowledgeUpdater"/>) и статистику пауз. Сборка из корня композиции: база, часы, конфигурация, пакет, контент, оценщик, ожидание.
/// </summary>
/// <remarks>
/// Поток: <see cref="StartSession"/> → цикл <see cref="LessonSession.NextTask"/> / <see cref="LessonSession.RunTaskAsync"/> → <see cref="LessonSession.FinishAsync"/>.
/// Ошибка сценария или оценщика не роняет занятие: она пишется в <see cref="ILessonLog"/>, попытка считается не оценённой.
/// Слова пакета идентифицируются написанием (<see cref="PackWord.Text"/>): так их называют цели заданий (<c>word/cat</c>).
/// Стиль письма — <c>pack.Manifest.Styles.Teach</c>, рука — правая, пока в профиле нет настройки.
/// </remarks>
public sealed class LessonService
{
    /// <summary>Версия планировщика, записываемая в <c>sessions.planner_version</c>.</summary>
    public const string PlannerVersion = "lesson-plan/1";

    /// <summary>Вид обычного занятия (<c>sessions.kind</c>).</summary>
    public const string RegularKind = "regular";

    private const string Language = "ru";

    internal IProgressDatabase Database { get; }

    internal IClock Clock { get; }

    internal ConfigSnapshot Config { get; }

    internal ContentPack Pack { get; }

    internal IAttemptEvaluator Evaluator { get; }

    internal ILessonLog Log { get; }

    internal IAssetLog? ExternalAssetLog { get; }

    internal ScenarioRegistry Registry { get; }

    internal ExerciseParams Params { get; }

    internal SessionPlanConfig PlanConfig { get; }

    internal AttemptFactsBuilder FactsBuilder { get; }

    internal KnowledgeUpdater Updater { get; }

    internal PauseLedgerConfig PauseConfig { get; }

    internal CompletionConfig Completion { get; }

    internal SupportRules Support { get; }

    internal AssetResolver Assets { get; }

    internal IReadOnlyDictionary<string, string> Translations { get; }

    internal IReadOnlyList<PlanWord> Words { get; }

    /// <summary>Создаёт сервис: читает числа из конфигурации и параметры упражнений из контента.</summary>
    /// <param name="database">База прогресса.</param>
    /// <param name="clock">Часы (время попыток и шагов сценариев).</param>
    /// <param name="config">Снимок конфигурации.</param>
    /// <param name="pack">Загруженный контент-пакет.</param>
    /// <param name="content">Источник контента (для <c>exercises/params.json</c>).</param>
    /// <param name="evaluator">Порт оценки письма.</param>
    /// <param name="delay">Ожидание сценариев («по памяти»); в тестах — мгновенное.</param>
    /// <param name="log">Журнал сбоев; <c>null</c> — не писать.</param>
    /// <param name="assetLog">Журнал отсутствующих ресурсов, куда пересылаются находки занятия; <c>null</c> — только в сводку.</param>
    /// <exception cref="ExerciseParamsException">Нет или неверен <c>params.json</c>.</exception>
    /// <exception cref="ConfigException">В конфигурации нет нужного числа.</exception>
    public LessonService(
        IProgressDatabase database, IClock clock, ConfigSnapshot config, ContentPack pack, IContentSource content,
        IAttemptEvaluator evaluator, IExerciseDelay delay, ILessonLog? log = null, IAssetLog? assetLog = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(delay);
        Database = database;
        Clock = clock;
        Config = config;
        Pack = pack;
        Evaluator = evaluator;
        Log = log ?? NullLessonLog.Instance;
        ExternalAssetLog = assetLog;

        Registry = new ScenarioRegistry(ScenarioCatalog.Block1(new ExerciseSteps(clock, delay)));
        IReadOnlySet<string> catalog = pack.Exercises is { } ex
            ? ex.Codes.ToHashSet(StringComparer.Ordinal)
            : Registry.Codes.ToHashSet(StringComparer.Ordinal);
        Params = ExerciseParamsLoader.Load(content, catalog);
        PlanConfig = SessionPlanConfig.FromSnapshot(config);
        FactsBuilder = AttemptFactsBuilder.FromSnapshot(config);
        Updater = KnowledgeUpdater.FromSnapshot(config);
        PauseConfig = PauseLedgerConfig.FromSnapshot(config);
        Completion = CompletionConfigReader.FromSnapshot(config);
        Support = new SupportRules(SupportConfig.FromSnapshot(config));
        Assets = new AssetResolver(pack, config);

        var translations = new Dictionary<string, string>(StringComparer.Ordinal);
        var words = new List<PlanWord>();
        foreach (PackWord w in pack.Words)
        {
            string? ru = w.Translation.TryGetValue(Language, out string? t) ? t : null;
            if (translations.ContainsKey(w.Text))
            {
                continue;
            }

            if (ru is not null)
            {
                translations[w.Text] = ru;
            }

            words.Add(new PlanWord(w.Text, w.Text, w.Themes, ru));
        }

        Translations = translations;
        Words = words;
    }

    /// <summary>
    /// Начинает занятие: читает знания профиля одной транзакцией, строит план (<see cref="SessionPlanner"/>), пишет строку <c>sessions</c>
    /// (<c>plan_json</c> — план через <see cref="LessonJsonContext"/>) и возвращает занятие.
    /// </summary>
    /// <param name="profileId">Профиль.</param>
    /// <param name="localDate">Локальная дата занятия.</param>
    public LessonSession StartSession(long profileId, DateOnly localDate)
    {
        using IProgressTransaction tx = Database.Begin();
        string style = Pack.Manifest.Styles.Teach;
        IReadOnlyList<ItemProgress> items = tx.Items.All(profileId);
        IReadOnlyList<CardState> cards = tx.Cards.All(profileId);
        IReadOnlyList<AttemptOutcome> outcomes = tx.Attempts.RecentOutcomes(profileId, PlanConfig.SuccessWindowSize);
        int ordinal = tx.Sessions.CountOnDate(profileId, localDate);
        PauseLedger pauses = tx.Pauses.Load(profileId, PauseConfig);

        ulong seed = Fnv1a64(profileId, localDate.DayNumber, ordinal);
        var letters = new Dictionary<string, LetterKnowledge>(StringComparer.Ordinal);
        var introducedWords = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var donePhrases = new HashSet<string>(StringComparer.Ordinal);
        string letterPrefix = $"letter/{style}/";
        // Буква «введена», если у неё есть головная карточка (были попытки) или статус не ниже «изучается»; строка item_state
        // с одним показом образца (E01 без попыток) буквой введённой не делает — она снова предлагается как новая.
        var cardLetters = new HashSet<string>(StringComparer.Ordinal);
        foreach (CardState c in cards)
        {
            if (c.Kind == CardKind.WriteSoundCursive && c.Item.Value.StartsWith(letterPrefix, StringComparison.Ordinal))
            {
                cardLetters.Add(c.Item.Value[letterPrefix.Length..]);
            }
        }

        foreach (ItemProgress item in items)
        {
            string id = item.Item.Value;
            if (id.StartsWith(letterPrefix, StringComparison.Ordinal))
            {
                string letter = id[letterPrefix.Length..];
                if (item.Status >= MasteryStatus.Learning || cardLetters.Contains(letter))
                {
                    letters[letter] = new LetterKnowledge(item.Status, item.Support.Level, item.FirstEncounterOn);
                }
            }
            else if (id.StartsWith("word/", StringComparison.Ordinal))
            {
                introducedWords[id["word/".Length..]] = item.FirstEncounterOn ?? localDate;
            }
            else if (id.StartsWith(LessonItems.PhrasePrefix, StringComparison.Ordinal))
            {
                donePhrases.Add(id[LessonItems.PhrasePrefix.Length..]);
            }
        }

        var input = new PlanningInput
        {
            Date = localDate,
            Seed = seed,
            Style = new StyleId(style),
            Handedness = Handedness.Right,
            LetterOrder = [.. Pack.Blocks.Blocks.SelectMany(b => b.Letters).Select(l => l.Letter)],
            Words = Words,
            Phrases = [.. (Pack.Phrases?.Phrases ?? []).Select(p => new PlanPhrase(p.Id, p.En))],
            Knowledge = new PlanKnowledge
            {
                Letters = letters,
                Cards = cards,
                IntroducedWords = introducedWords,
                DonePhrases = donePhrases,
                RecentOutcomes = outcomes,
            },
        };
        SessionPlan plan = new SessionPlanner(PlanConfig).Plan(input);
        string planJson = JsonSerializer.Serialize(plan, LessonJsonContext.Default.SessionPlan);
        long sessionId = tx.Sessions.Start(profileId, new NewSession(RegularKind, localDate, PlannerVersion, Config.ConfigHash, unchecked((long)seed), planJson));
        tx.Commit();

        var introducedTexts = new HashSet<string>(introducedWords.Keys, StringComparer.Ordinal);
        foreach (TaskSpec t in plan.Tasks.Where(t => t.ExerciseCode == "E37"))
        {
            introducedTexts.Add(t.Target.Value);
        }

        var runtime = new SessionRuntime(plan, PlanConfig, new Pcg32(seed, 4));
        return new LessonSession(this, profileId, sessionId, localDate, plan, runtime, pauses, introducedTexts);
    }

    /// <summary>FNV-1a, 64 бита, по байтам целых чисел (little-endian): стабильный хеш для зерна занятия.</summary>
    internal static ulong Fnv1a64(params long[] values)
    {
        const ulong offset = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        ulong hash = offset;
        Span<byte> buffer = stackalloc byte[8];
        foreach (long value in values)
        {
            BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
            foreach (byte b in buffer)
            {
                hash ^= b;
                hash *= prime;
            }
        }

        return hash;
    }

    /// <summary>FNV-1a от зерна задания и текста: детерминированный порядок дистракторов.</summary>
    internal static ulong Fnv1a64(ulong seed, string text)
    {
        const ulong prime = 1099511628211UL;
        ulong hash = Fnv1a64(unchecked((long)seed));
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash *= prime;
        }

        return hash;
    }
}
