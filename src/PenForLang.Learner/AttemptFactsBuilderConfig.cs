using System.Collections.Immutable;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>Какие оси зачисляются при данном способе письма (<c>learner.implicitCredit.*Axes</c>).</summary>
/// <param name="Selection">Зачисляется ось выбора.</param>
/// <param name="Execution">Зачисляется ось исполнения.</param>
public readonly record struct CreditedAxes(bool Selection, bool Execution);

/// <summary>
/// Числа сборщика фактов из снимка конфигурации (<c>learner.json → implicitCredit</c>; <c>thresholds.json</c>: пороги формы, медленно,
/// латентность, мягкость процессных ошибок). Литералов порогов в коде нет.
/// </summary>
public sealed record AttemptFactsBuilderConfig
{
    private const string Credit = "learner.implicitCredit.";

    /// <summary>Процессные стоп-ошибки жёсткие (<c>thresholds.processErrorsHard</c>).</summary>
    public required bool ProcessErrorsHard { get; init; }

    /// <summary>Оси при диктанте, письме по памяти и спринте (<c>dictationAxes</c>).</summary>
    public required CreditedAxes DictationAxes { get; init; }

    /// <summary>Оси при копировании и обводке (<c>copyAxes</c>).</summary>
    public required CreditedAxes CopyAxes { get; init; }

    /// <summary>Порог формы «верно» по <see cref="FormBand"/> (индекс — значение перечисления).</summary>
    public required ImmutableArray<double> FormForCorrect { get; init; }

    /// <summary>На сколько форма может быть ниже порога, оставаясь «медленно», а не «неверно» (<c>slowBand</c>).</summary>
    public required double SlowBand { get; init; }

    /// <summary>Порог латентности буквы, мс.</summary>
    public required int LatencyLetterMs { get; init; }

    /// <summary>Порог латентности слова, мс.</summary>
    public required int LatencyWordMs { get; init; }

    /// <summary>Оси, которые зачисляет E39 карточке значения (<c>implicitCredit.meaningRecall.axes</c>).</summary>
    public required CreditedAxes MeaningAxes { get; init; }

    /// <summary>Доля верных графем слова, с которой E39 даёт «верно» по значению (<c>vocab.correctGraphemeShare</c>, М §14.4).</summary>
    public required double CorrectGraphemeShare { get; init; }

    /// <summary>Читает числа из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, неверный тип или значение, которое код не умеет; в сообщении — все проблемы сразу.</exception>
    public static AttemptFactsBuilderConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();

        bool hard = Read(issues, ConfigKeys.ProcessErrorsHard, () => snapshot.GetBool(ConfigKeys.ProcessErrorsHard));
        CreditedAxes dictation = ReadAxes(snapshot, issues, Credit + "dictationAxes");
        CreditedAxes copy = ReadAxes(snapshot, issues, Credit + "copyAxes");
        CreditedAxes meaning = ReadAxes(snapshot, issues, Credit + "meaningRecall.axes");
        double graphemeShare = Read(issues, "learner.vocab.correctGraphemeShare", () => snapshot.GetDouble("learner.vocab.correctGraphemeShare"));
        Require(issues, Credit + "meaningRecall.alsoCredits", () => snapshot.GetString(Credit + "meaningRecall.alsoCredits"), "write:word");

        // Эти три правила применяет Leitner.Apply и не умеет иначе: другое значение в файле — ошибка, а не тихое расхождение.
        Require(issues, Credit + "onlyIfDue", () => snapshot.GetBool(Credit + "onlyIfDue"), true);
        Require(issues, Credit + "maxAdvancesPerDay", () => snapshot.GetInt(Credit + "maxAdvancesPerDay"), 1);
        Require(issues, Credit + "paperChangesBoxes", () => snapshot.GetBool(Credit + "paperChangesBoxes"), false);

        var forms = new double[Enum.GetValues<FormBand>().Length];
        foreach (FormBand band in Enum.GetValues<FormBand>())
        {
            string key = "thresholds.formForCorrect." + char.ToLowerInvariant(band.ToString()[0]) + band.ToString()[1..];
            forms[(int)band] = Read(issues, key, () => snapshot.GetDouble(key));
        }

        double slowBand = Read(issues, "thresholds.slowBand", () => snapshot.GetDouble("thresholds.slowBand"));
        int letterMs = Read(issues, "thresholds.latencyMs.letter", () => snapshot.GetInt("thresholds.latencyMs.letter"));
        int wordMs = Read(issues, "thresholds.latencyMs.word", () => snapshot.GetInt("thresholds.latencyMs.word"));

        if (issues.Count == 0)
        {
            if (slowBand < 0 || forms.Any(f => f < 0 || f > 1))
            {
                issues.Add("thresholds.formForCorrect / slowBand: thresholds must be in 0..1 and slowBand must not be negative");
            }

            if (graphemeShare is <= 0 or > 1)
            {
                issues.Add("learner.vocab.correctGraphemeShare: the share must be in (0, 1]");
            }

            if (letterMs <= 0 || wordMs <= 0)
            {
                issues.Add("thresholds.latencyMs: thresholds must be positive");
            }
        }

        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return new AttemptFactsBuilderConfig
        {
            ProcessErrorsHard = hard,
            DictationAxes = dictation,
            CopyAxes = copy,
            MeaningAxes = meaning,
            CorrectGraphemeShare = graphemeShare,
            FormForCorrect = [.. forms],
            SlowBand = slowBand,
            LatencyLetterMs = letterMs,
            LatencyWordMs = wordMs,
        };
    }

    private static CreditedAxes ReadAxes(ConfigSnapshot snapshot, List<string> issues, string key)
    {
        ImmutableArray<string> names = Read(issues, key, () => snapshot.GetStringArray(key));
        if (names.IsDefault)
        {
            return default;
        }

        if (names.Length == 0)
        {
            issues.Add($"{key}: the set of credited axes must not be empty");
        }

        if (names.Distinct().Count() != names.Length)
        {
            issues.Add($"{key}: duplicate axes");
        }

        foreach (string name in names)
        {
            if (name is not ("selection" or "execution"))
            {
                issues.Add($"{key}: unknown axis '{name}', expected 'selection' or 'execution'");
            }
        }

        return new CreditedAxes(names.Contains("selection"), names.Contains("execution"));
    }

    private static void Require<T>(List<string> issues, string key, Func<T> read, T expected)
    {
        T actual = Read(issues, key, read);
        if (issues.Count > 0 && actual is null)
        {
            return;
        }

        if (!EqualityComparer<T>.Default.Equals(actual, expected) && !IsMissing(issues, key))
        {
            issues.Add($"{key}: unsupported value '{actual}', only '{expected}' is implemented (Leitner.Apply applies this rule itself)");
        }
    }

    private static bool IsMissing(List<string> issues, string key) => issues.Any(i => i.StartsWith(key + ":", StringComparison.Ordinal));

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
