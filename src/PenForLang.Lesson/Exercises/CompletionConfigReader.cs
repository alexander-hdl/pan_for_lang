using PenForLang.Core.Config;

namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Адаптер «<see cref="ConfigSnapshot"/> → <see cref="CompletionConfig"/>»: срез <c>thresholds.json → completion</c> (ARCHITECTURE.md §3.6).
/// Миллисекунды из файла становятся <see cref="TimeSpan"/>; числовых литералов здесь нет.
/// </summary>
public static class CompletionConfigReader
{
    /// <summary>Читает числа завершения попытки из снимка.</summary>
    /// <exception cref="ConfigException">Ключа нет, у значения другой тип или числа несогласованы; в сообщении — имена всех проблемных ключей.</exception>
    public static CompletionConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        KindCompletionConfig? word = ReadKind(snapshot, "word", issues);
        KindCompletionConfig? letter = ReadKind(snapshot, "letter", issues);
        int? minSamples = Read(issues, ConfigKeys.CompletionPrefix + ".pauseStatsMinSamples", () => snapshot.GetInt(ConfigKeys.CompletionPrefix + ".pauseStatsMinSamples"));
        if (issues.Count > 0 || word is null || letter is null || minSamples is null)
        {
            throw new ConfigException(issues);
        }

        try
        {
            return new CompletionConfig(word, letter, minSamples.Value);
        }
        catch (ArgumentException ex)
        {
            throw new ConfigException([$"{ConfigKeys.CompletionPrefix}: {ex.Message}"]);
        }
    }

    private static KindCompletionConfig? ReadKind(ConfigSnapshot s, string kind, List<string> issues)
    {
        string p = ConfigKeys.CompletionPrefix + "." + kind + ".";
        int before = issues.Count;
        TimeSpan? tEndMin = Ms(s, p + "tEndMinMs", issues);
        double? factor = Read(issues, p + "tEndMedianFactor", () => s.GetDouble(p + "tEndMedianFactor"));
        TimeSpan? tEndMax = Ms(s, p + "tEndMaxMs", issues);
        double? minProgress = Read(issues, p + "minProgress", () => s.GetDouble(p + "minProgress"));
        bool? rightOfEnd = Read(issues, p + "requireRightOfEnd", () => s.GetBool(p + "requireRightOfEnd"));
        TimeSpan? askAfter = Ms(s, p + "askAfterMs", issues);
        if (issues.Count > before)
        {
            return null;
        }

        try
        {
            return new KindCompletionConfig(tEndMin!.Value, factor!.Value, tEndMax!.Value, minProgress!.Value, rightOfEnd!.Value, askAfter!.Value);
        }
        catch (ArgumentException ex)
        {
            issues.Add($"{p.TrimEnd('.')}: {ex.Message}");
            return null;
        }
    }

    private static TimeSpan? Ms(ConfigSnapshot s, string key, List<string> issues)
    {
        double? ms = Read(issues, key, () => s.GetDouble(key));
        if (ms is null)
        {
            return null;
        }

        try
        {
            return TimeSpan.FromMilliseconds(ms.Value);
        }
        catch (OverflowException)
        {
            issues.Add($"{key}: {ms.Value} ms is out of range of TimeSpan");
            return null;
        }
    }

    private static T? Read<T>(List<string> issues, string key, Func<T> read)
        where T : struct
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
        {
            issues.Add($"{key}: {(ex is KeyNotFoundException ? "key is missing" : ex.Message)}");
            return null;
        }
    }
}
