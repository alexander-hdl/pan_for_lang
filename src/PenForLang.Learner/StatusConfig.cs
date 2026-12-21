using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>
/// Числа правил статусов (<c>learner.json → status</c>, М §8.2, и <c>thresholds.json → processErrorsHard</c>, М FR-7).
/// Литералов порогов в коде правил нет: всё читает <see cref="FromSnapshot"/>.
/// </summary>
public sealed record StatusConfig
{
    /// <summary>Ключи, которые читает <see cref="FromSnapshot"/> (общий префикс — <c>learner.status</c>).</summary>
    public static class Keys
    {
        /// <summary>Раздел статусов.</summary>
        public const string Prefix = "learner.status";

        /// <summary>«Знакома»: верных по памяти.</summary>
        public const string FamiliarCorrect = Prefix + ".familiar.correctFromMemory";

        /// <summary>«Освоена»: верных по памяти.</summary>
        public const string MasteredCorrect = Prefix + ".mastered.correctFromMemory";

        /// <summary>«Освоена»: разных дней.</summary>
        public const string MasteredDistinctDays = Prefix + ".mastered.distinctDays";

        /// <summary>«Освоена»: порог формы.</summary>
        public const string MasteredMinForm = Prefix + ".mastered.minForm";

        /// <summary>«Освоена»: нужен диктант слова.</summary>
        public const string MasteredRequiresDictation = Prefix + ".mastered.requiresDictation";

        /// <summary>«Устойчива»: наименьшая коробка головной карточки.</summary>
        public const string StableHeadMinBox = Prefix + ".stable.headMinBox";

        /// <summary>«Устойчива»: интервал до верной попытки на L0, дней.</summary>
        public const string StableHeadMinIntervalDays = Prefix + ".stable.headMinIntervalDays";

        /// <summary>«Устойчива»: окно «без стоп-ошибок».</summary>
        public const string StableCleanLastN = Prefix + ".stable.cleanLastN";

        /// <summary>«Устойчива»: контекстов.</summary>
        public const string StableMinContexts = Prefix + ".stable.minContexts";

        /// <summary>«Автоматизирована»: спринтов подряд.</summary>
        public const string AutomatedSprintsInRow = Prefix + ".automated.sprintsInRow";

        /// <summary>«Автоматизирована»: порог формы.</summary>
        public const string AutomatedMinForm = Prefix + ".automated.minForm";

        /// <summary>Заглавная: верных в изоляции.</summary>
        public const string CapitalIsolatedCorrect = Prefix + ".capital.isolatedCorrect";

        /// <summary>Заглавная: разных дней.</summary>
        public const string CapitalDistinctDays = Prefix + ".capital.distinctDays";

        /// <summary>Заглавная: верных применений в начале фразы.</summary>
        public const string CapitalPhraseStartUses = Prefix + ".capital.phraseStartUses";

        /// <summary>Заглавная: окно процесса (единственный владелец — <see cref="ConfigKeys.StatusCapitalProcessWindow"/>).</summary>
        public const string CapitalProcessWindow = ConfigKeys.StatusCapitalProcessWindow;

        /// <summary>Заглавная: доля попыток с верным процессом.</summary>
        public const string CapitalProcessShare = Prefix + ".capital.processShare";

        /// <summary>Заглавная: порог формы.</summary>
        public const string CapitalMinForm = Prefix + ".capital.minForm";

        /// <summary>Соединение: верных экземпляров.</summary>
        public const string JoinCorrectInstances = Prefix + ".joinFamily.correctInstances";

        /// <summary>Соединение: разных пар.</summary>
        public const string JoinDistinctPairs = Prefix + ".joinFamily.distinctPairs";

        /// <summary>Соединение: разных дней.</summary>
        public const string JoinDistinctDays = Prefix + ".joinFamily.distinctDays";

        /// <summary>JF9: верных экземпляров.</summary>
        public const string Jf9CorrectInstances = Prefix + ".joinFamily.jf9.correctInstances";

        /// <summary>JF9: разных пар.</summary>
        public const string Jf9DistinctPairs = Prefix + ".joinFamily.jf9.distinctPairs";

        /// <summary>Слово: верных диктантов.</summary>
        public const string WordCorrectDictations = Prefix + ".word.correctDictations";

        /// <summary>Слово: разных дней.</summary>
        public const string WordDistinctDays = Prefix + ".word.distinctDays";

        /// <summary>Слово: допустимо лишних отрывов.</summary>
        public const string WordExtraLiftsAllowed = Prefix + ".word.extraLiftsAllowed";

        /// <summary>Слово: коробка карточки значения для «освоено по значению».</summary>
        public const string WordMeaningBox = Prefix + ".word.meaningBox";

        /// <summary>Понижение: стоп-ошибок подряд для «освоена» → «знакома».</summary>
        public const string DemoteStopErrorsInRow = Prefix + ".demote.masteredToFamiliarStopErrorsInRow";
    }

    /// <summary>«Знакома»: верных по памяти.</summary>
    public required int FamiliarCorrect { get; init; }

    /// <summary>«Освоена»: верных по памяти.</summary>
    public required int MasteredCorrect { get; init; }

    /// <summary>«Освоена»: разных дней.</summary>
    public required int MasteredDistinctDays { get; init; }

    /// <summary>«Освоена»: порог формы.</summary>
    public required double MasteredMinForm { get; init; }

    /// <summary>«Освоена»: среди верных есть диктант слова.</summary>
    public required bool MasteredRequiresDictation { get; init; }

    /// <summary>«Устойчива»: наименьшая коробка головной карточки.</summary>
    public required int StableHeadMinBox { get; init; }

    /// <summary>«Устойчива»: интервал, дней.</summary>
    public required int StableMinIntervalDays { get; init; }

    /// <summary>«Устойчива»: окно последних попыток без стоп-ошибок.</summary>
    public required int StableCleanLastN { get; init; }

    /// <summary>«Устойчива»: контекстов.</summary>
    public required int StableMinContexts { get; init; }

    /// <summary>«Автоматизирована»: спринтов подряд.</summary>
    public required int AutomatedSprintsInRow { get; init; }

    /// <summary>«Автоматизирована»: порог формы.</summary>
    public required double AutomatedMinForm { get; init; }

    /// <summary>Заглавная: верных в изоляции.</summary>
    public required int CapitalIsolatedCorrect { get; init; }

    /// <summary>Заглавная: разных дней.</summary>
    public required int CapitalDistinctDays { get; init; }

    /// <summary>Заглавная: применений в начале фразы.</summary>
    public required int CapitalPhraseStartUses { get; init; }

    /// <summary>Заглавная: окно процесса.</summary>
    public required int CapitalProcessWindow { get; init; }

    /// <summary>Заглавная: доля попыток с верным процессом.</summary>
    public required double CapitalProcessShare { get; init; }

    /// <summary>Заглавная: порог формы.</summary>
    public required double CapitalMinForm { get; init; }

    /// <summary>Соединение: верных экземпляров.</summary>
    public required int JoinCorrectInstances { get; init; }

    /// <summary>Соединение: разных пар.</summary>
    public required int JoinDistinctPairs { get; init; }

    /// <summary>Соединение: разных дней.</summary>
    public required int JoinDistinctDays { get; init; }

    /// <summary>JF9: верных экземпляров.</summary>
    public required int Jf9CorrectInstances { get; init; }

    /// <summary>JF9: разных пар.</summary>
    public required int Jf9DistinctPairs { get; init; }

    /// <summary>Слово: верных диктантов.</summary>
    public required int WordCorrectDictations { get; init; }

    /// <summary>Слово: разных дней.</summary>
    public required int WordDistinctDays { get; init; }

    /// <summary>Слово: допустимо лишних отрывов.</summary>
    public required int WordExtraLiftsAllowed { get; init; }

    /// <summary>Слово: коробка значения.</summary>
    public required int WordMeaningBox { get; init; }

    /// <summary>Стоп-ошибок подряд для понижения «освоена» → «знакома».</summary>
    public required int DemoteStopErrorsInRow { get; init; }

    /// <summary>Процессные стоп-ошибки жёсткие (<c>thresholds.processErrorsHard</c>): понижают статус (М FR-7).</summary>
    public required bool ProcessErrorsHard { get; init; }

    /// <summary>Читает числа из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, значение другого типа или недопустимое; в сообщении — все проблемы сразу.</exception>
    public static StatusConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();

        int Count(string key)
        {
            int before = issues.Count;
            int v = Read(issues, key, () => snapshot.GetInt(key));
            if (issues.Count == before && v < 1)
            {
                issues.Add($"{key}: must be at least 1");
            }

            return v;
        }

        double Fraction(string key)
        {
            int before = issues.Count;
            double v = Read(issues, key, () => snapshot.GetDouble(key));
            if (issues.Count == before && !(v > 0 && v <= 1))
            {
                issues.Add($"{key}: must be in (0, 1]");
            }

            return v;
        }

        int liftsBefore = issues.Count;
        int lifts = Read(issues, Keys.WordExtraLiftsAllowed, () => snapshot.GetInt(Keys.WordExtraLiftsAllowed));
        if (issues.Count == liftsBefore && lifts < 0)
        {
            issues.Add($"{Keys.WordExtraLiftsAllowed}: must not be negative");
        }

        var cfg = new StatusConfig
        {
            FamiliarCorrect = Count(Keys.FamiliarCorrect),
            MasteredCorrect = Count(Keys.MasteredCorrect),
            MasteredDistinctDays = Count(Keys.MasteredDistinctDays),
            MasteredMinForm = Fraction(Keys.MasteredMinForm),
            MasteredRequiresDictation = Read(issues, Keys.MasteredRequiresDictation, () => snapshot.GetBool(Keys.MasteredRequiresDictation)),
            StableHeadMinBox = Count(Keys.StableHeadMinBox),
            StableMinIntervalDays = Count(Keys.StableHeadMinIntervalDays),
            StableCleanLastN = Count(Keys.StableCleanLastN),
            StableMinContexts = Count(Keys.StableMinContexts),
            AutomatedSprintsInRow = Count(Keys.AutomatedSprintsInRow),
            AutomatedMinForm = Fraction(Keys.AutomatedMinForm),
            CapitalIsolatedCorrect = Count(Keys.CapitalIsolatedCorrect),
            CapitalDistinctDays = Count(Keys.CapitalDistinctDays),
            CapitalPhraseStartUses = Count(Keys.CapitalPhraseStartUses),
            CapitalProcessWindow = Count(Keys.CapitalProcessWindow),
            CapitalProcessShare = Fraction(Keys.CapitalProcessShare),
            CapitalMinForm = Fraction(Keys.CapitalMinForm),
            JoinCorrectInstances = Count(Keys.JoinCorrectInstances),
            JoinDistinctPairs = Count(Keys.JoinDistinctPairs),
            JoinDistinctDays = Count(Keys.JoinDistinctDays),
            Jf9CorrectInstances = Count(Keys.Jf9CorrectInstances),
            Jf9DistinctPairs = Count(Keys.Jf9DistinctPairs),
            WordCorrectDictations = Count(Keys.WordCorrectDictations),
            WordDistinctDays = Count(Keys.WordDistinctDays),
            WordExtraLiftsAllowed = lifts,
            WordMeaningBox = Count(Keys.WordMeaningBox),
            DemoteStopErrorsInRow = Count(Keys.DemoteStopErrorsInRow),
            ProcessErrorsHard = Read(issues, ConfigKeys.ProcessErrorsHard, () => snapshot.GetBool(ConfigKeys.ProcessErrorsHard)),
        };

        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return cfg;
    }

    private static T Read<T>(List<string> issues, string key, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
        {
            issues.Add($"{key}: {(ex is KeyNotFoundException ? "key is missing" : ex.Message)}");
            return default!;
        }
    }
}
