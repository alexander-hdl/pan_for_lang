using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Learner;

namespace PenForLang.Lesson.Session;

/// <summary>Шаг сценария новой буквы или возврата: код упражнения и уровень опоры.</summary>
/// <param name="ExerciseCode">Код упражнения (<c>E04</c>).</param>
/// <param name="Level">Уровень опоры.</param>
public sealed record PlanStep(string ExerciseCode, SupportLevel Level);

/// <summary>Числа планировщика и рантайма. Все значения берутся из конфигурации (<c>content/config</c>), в коде их нет.</summary>
public sealed record SessionPlanConfig
{
    /// <summary>Новых букв за занятие (<c>thresholds.newPerSession.letters</c>).</summary>
    public required int NewLettersPerSession { get; init; }

    /// <summary>Новых слов за занятие (<c>thresholds.activeWords.newPerSessionMax</c>).</summary>
    public required int NewWordsPerSession { get; init; }

    /// <summary>Новых слов за скользящие 7 дней (<c>learner.vocab.newPerWeekMax</c>).</summary>
    public required int NewWordsPerWeek { get; init; }

    /// <summary>Новых слов одной темы за занятие (<c>learner.vocab.maxNewPerTheme</c>).</summary>
    public required int MaxNewPerTheme { get; init; }

    /// <summary>
    /// Порог отдельных заданий повторения в плане (<c>thresholds.loadAndNew.maxSeparateReviewTasks</c>, М §8.3): больше — новое не вводится.
    /// Повторение этим числом не обрезается.
    /// </summary>
    public required int MaxSeparateReviewTasks { get; init; }

    /// <summary>Порог просроченных карточек значения (<c>thresholds.loadAndNew.maxOverdueMeaningCards</c>).</summary>
    public required int MaxOverdueMeaningCards { get; init; }

    /// <summary>Порог успешности по окну (<c>thresholds.loadAndNew.minSuccess20</c>).</summary>
    public required double MinSuccess { get; init; }

    /// <summary>Размер окна успешности (<c>thresholds.successWindow.size</c>).</summary>
    public required int SuccessWindowSize { get; init; }

    /// <summary>Окно повтора после ошибки для букв (<c>learner.leitner.box0.requeueAfterTasks</c>).</summary>
    public required RequeueWindow LetterRequeue { get; init; }

    /// <summary>Окно повтора после ошибки для слов (<c>learner.vocab.requeueAfterTasks</c>).</summary>
    public required RequeueWindow WordRequeue { get; init; }

    /// <summary>Потолок заданий (<c>scheduler.plan.maxTasks</c>).</summary>
    public required int MaxTasks { get; init; }

    /// <summary>Шаги новой буквы (<c>scheduler.plan.newLetterSteps</c>).</summary>
    public required IReadOnlyList<PlanStep> NewLetterSteps { get; init; }

    /// <summary>Возврат новой буквы в конце (<c>scheduler.plan.endReturnLetter</c>).</summary>
    public required PlanStep EndReturnLetter { get; init; }

    /// <summary>Диктантов за занятие (<c>scheduler.plan.maxDictations</c>).</summary>
    public required int MaxDictations { get; init; }

    /// <summary>Заданий чтения за занятие (<c>scheduler.plan.maxReadTasks</c>).</summary>
    public required int MaxReadTasks { get; init; }

    /// <summary>Минимум введённых слов с переводом для чтения (<c>scheduler.plan.minWordsForRead</c>).</summary>
    public required int MinWordsForRead { get; init; }

    /// <summary>Фраз за занятие (<c>scheduler.plan.maxPhrases</c>).</summary>
    public required int MaxPhrases { get; init; }

    /// <summary>Повторов одного элемента за занятие (<c>scheduler.plan.maxRequeuesPerItem</c>).</summary>
    public required int MaxRequeuesPerItem { get; init; }

    /// <summary>Уровень опоры нового слова E37 (<c>scheduler.plan.levels.E37</c>).</summary>
    public required SupportLevel LevelNewWord { get; init; }

    /// <summary>Уровень опоры фразы E21 (<c>scheduler.plan.levels.E21</c>).</summary>
    public required SupportLevel LevelPhrase { get; init; }

    /// <summary>Уровень опоры диктанта E16 (<c>scheduler.plan.levels.E16</c>).</summary>
    public required SupportLevel LevelDictation { get; init; }

    /// <summary>Уровень опоры повторения значения E39 (<c>scheduler.plan.levels.E39</c>).</summary>
    public required SupportLevel LevelMeaning { get; init; }

    /// <summary>Уровень опоры чтения E14 (<c>scheduler.plan.levels.E14</c>).</summary>
    public required SupportLevel LevelRead { get; init; }

    /// <summary>Нижняя граница опоры повторения буквы E04 (<c>scheduler.plan.levels.E04</c>).</summary>
    public required SupportLevel LevelReviewLetterFloor { get; init; }

    /// <summary>Читает конфигурацию из снимка.</summary>
    /// <exception cref="ConfigException">Ключа нет, тип не тот или значение вне допустимого.</exception>
    public static SessionPlanConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();

        T Read<T>(string key, Func<T> read, T fallback)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
            {
                issues.Add($"{key}: {e.Message}");
                return fallback;
            }
        }

        int Int(string key, int min)
        {
            int v = Read(key, () => snapshot.GetInt(key), min);
            if (v < min)
            {
                issues.Add($"{key}: must be >= {min}");
            }

            return v;
        }

        RequeueWindow Window(string key)
        {
            var arr = Read(key, () => snapshot.GetIntArray(key), default);
            if (arr.IsDefault || arr.Length != 2 || arr[0] < 1 || arr[1] < arr[0])
            {
                issues.Add($"{key}: must be [min, max] with 1 <= min <= max");
                return new RequeueWindow(1, 1);
            }

            return new RequeueWindow(arr[0], arr[1]);
        }

        PlanStep Step(string key, string text)
        {
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && Enum.TryParse(text[(colon + 1)..], false, out SupportLevel level) && level is >= SupportLevel.L4 and <= SupportLevel.L0)
            {
                return new PlanStep(text[..colon], level);
            }

            issues.Add($"{key}: '{text}' must look like 'E04:L2'");
            return new PlanStep("E04", SupportLevel.L1);
        }

        SupportLevel Level(string code)
        {
            string key = "scheduler.plan.levels." + code;
            string text = Read(key, () => snapshot.GetString(key), "L1");
            if (Enum.TryParse(text, false, out SupportLevel level) && level is >= SupportLevel.L4 and <= SupportLevel.L0 && text.Length == 2)
            {
                return level;
            }

            issues.Add($"{key}: '{text}' must be one of L4..L0");
            return SupportLevel.L1;
        }

        int letters = Int("thresholds.newPerSession.letters", 0);
        int words = Int("thresholds.activeWords.newPerSessionMax", 0);
        int perWeek = Int("learner.vocab.newPerWeekMax", 0);
        int perTheme = Int("learner.vocab.maxNewPerTheme", 1);
        int review = Int("thresholds.loadAndNew.maxSeparateReviewTasks", 0);
        int overdue = Int("thresholds.loadAndNew.maxOverdueMeaningCards", 0);
        double success = Read("thresholds.loadAndNew.minSuccess20", () => snapshot.GetDouble("thresholds.loadAndNew.minSuccess20"), 0.0);
        int window = Int("thresholds.successWindow.size", 1);
        RequeueWindow letterWindow = Window("learner.leitner.box0.requeueAfterTasks");
        RequeueWindow wordWindow = Window("learner.vocab.requeueAfterTasks");
        int maxTasks = Int("scheduler.plan.maxTasks", 1);
        var steps = Read("scheduler.plan.newLetterSteps", () => snapshot.GetStringArray("scheduler.plan.newLetterSteps"), default);
        string endReturn = Read("scheduler.plan.endReturnLetter", () => snapshot.GetString("scheduler.plan.endReturnLetter"), "E07:L1");
        int dictations = Int("scheduler.plan.maxDictations", 0);
        int reads = Int("scheduler.plan.maxReadTasks", 0);
        int minRead = Int("scheduler.plan.minWordsForRead", 1);
        int phrases = Int("scheduler.plan.maxPhrases", 0);
        int perItem = Int("scheduler.plan.maxRequeuesPerItem", 0);
        SupportLevel levelE37 = Level("E37");
        SupportLevel levelE21 = Level("E21");
        SupportLevel levelE16 = Level("E16");
        SupportLevel levelE39 = Level("E39");
        SupportLevel levelE14 = Level("E14");
        SupportLevel levelE04 = Level("E04");
        if (steps.IsDefaultOrEmpty && issues.Count == 0)
        {
            issues.Add("scheduler.plan.newLetterSteps: must not be empty");
        }

        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        var parsed = steps.Select(s => Step("scheduler.plan.newLetterSteps", s)).ToList();
        PlanStep ret = Step("scheduler.plan.endReturnLetter", endReturn);
        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return new SessionPlanConfig
        {
            NewLettersPerSession = letters,
            NewWordsPerSession = words,
            NewWordsPerWeek = perWeek,
            MaxNewPerTheme = perTheme,
            MaxSeparateReviewTasks = review,
            MaxOverdueMeaningCards = overdue,
            MinSuccess = success,
            SuccessWindowSize = window,
            LetterRequeue = letterWindow,
            WordRequeue = wordWindow,
            MaxTasks = maxTasks,
            NewLetterSteps = parsed,
            EndReturnLetter = ret,
            MaxDictations = dictations,
            MaxReadTasks = reads,
            MinWordsForRead = minRead,
            MaxPhrases = phrases,
            MaxRequeuesPerItem = perItem,
            LevelNewWord = levelE37,
            LevelPhrase = levelE21,
            LevelDictation = levelE16,
            LevelMeaning = levelE39,
            LevelRead = levelE14,
            LevelReviewLetterFloor = levelE04,
        };
    }
}
