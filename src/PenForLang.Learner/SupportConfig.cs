using System.Collections.Immutable;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>Ключи конфигурации опоры и пауз (<c>thresholds.json</c>, М §4.1, FR-4). Держим здесь: общий <c>ConfigKeys</c> не правим.</summary>
public static class SupportConfigKeys
{
    /// <summary>Раздел опоры.</summary>
    public const string SupportPrefix = "thresholds.support";

    /// <summary>Сколько верных попыток подряд снимают ступень опоры.</summary>
    public const string DownAfterCorrectInRow = SupportPrefix + ".downAfterCorrectInRow";

    /// <summary>Сколько процессных ошибок подряд возвращают ступень опоры.</summary>
    public const string UpAfterProcessErrorsInRow = SupportPrefix + ".upAfterProcessErrorsInRow";

    /// <summary>Сколько ступеней вниз за сессию.</summary>
    public const string MaxDownStepsPerSession = SupportPrefix + ".maxDownStepsPerSession";

    /// <summary>Задержки «по памяти», мс.</summary>
    public const string MemoryDelaysMs = SupportPrefix + ".memoryDelaysMs";

    /// <summary>Раздел порогов формы по статусам.</summary>
    public const string FormForCorrectPrefix = "thresholds.formForCorrect";

    /// <summary>Сколько последних отсчётов пауз хранится на вид упражнения (<c>thresholds.json</c>, схема).</summary>
    public const string PauseStatsWindowSamples = "thresholds.completion.pauseStatsWindowSamples";

    /// <summary>Порог паузы внутри слова, мс: более короткие промежутки между штрихами паузами не считаются.</summary>
    public const string PauseInsideWordMs = "thresholds.pauseInsideWordMs";

    /// <summary>Ключи статусов в <c>formForCorrect</c>.</summary>
    public static readonly ImmutableArray<string> FormStatusKeys = ["learning", "familiar", "mastered", "stable", "sprint", "capital"];
}

/// <summary>Числа правил опоры из снимка конфигурации (М §4.1, ARCHITECTURE.md §3.6).</summary>
public sealed record SupportConfig
{
    /// <summary>Верных попыток подряд для снятия ступени.</summary>
    public required int DownAfterCorrectInRow { get; init; }

    /// <summary>Процессных ошибок подряд для возврата ступени.</summary>
    public required int UpAfterProcessErrorsInRow { get; init; }

    /// <summary>Не больше стольких ступеней вниз за сессию.</summary>
    public required int MaxDownStepsPerSession { get; init; }

    /// <summary>Задержки «по памяти» по шагам, мс.</summary>
    public required ImmutableArray<int> MemoryDelaysMs { get; init; }

    /// <summary>Порог формы «верно» по ключу статуса (<c>learning</c>, <c>mastered</c> …).</summary>
    public required ImmutableDictionary<string, double> FormForCorrect { get; init; }

    /// <summary>Читает числа из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, неверный тип или противоречивое значение; в сообщении — все проблемы.</exception>
    public static SupportConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        int down = SupportRead.Read(issues, SupportConfigKeys.DownAfterCorrectInRow, () => snapshot.GetInt(SupportConfigKeys.DownAfterCorrectInRow));
        int up = SupportRead.Read(issues, SupportConfigKeys.UpAfterProcessErrorsInRow, () => snapshot.GetInt(SupportConfigKeys.UpAfterProcessErrorsInRow));
        int maxDown = SupportRead.Read(issues, SupportConfigKeys.MaxDownStepsPerSession, () => snapshot.GetInt(SupportConfigKeys.MaxDownStepsPerSession));
        ImmutableArray<int> delays = SupportRead.Read(issues, SupportConfigKeys.MemoryDelaysMs, () => snapshot.GetIntArray(SupportConfigKeys.MemoryDelaysMs));

        var forms = ImmutableDictionary.CreateBuilder<string, double>();
        foreach (string status in SupportConfigKeys.FormStatusKeys)
        {
            string key = SupportConfigKeys.FormForCorrectPrefix + "." + status;
            int before = issues.Count;
            double value = SupportRead.Read(issues, key, () => snapshot.GetDouble(key));
            if (issues.Count == before && !(value > 0 && value <= 1))
            {
                issues.Add($"{key}: must be in (0, 1]");
            }

            forms[status] = value;
        }

        if (issues.Count == 0)
        {
            if (down < 1)
            {
                issues.Add($"{SupportConfigKeys.DownAfterCorrectInRow}: must be at least 1");
            }

            if (up < 1)
            {
                issues.Add($"{SupportConfigKeys.UpAfterProcessErrorsInRow}: must be at least 1");
            }

            if (maxDown < 0)
            {
                issues.Add($"{SupportConfigKeys.MaxDownStepsPerSession}: must not be negative");
            }

            if (delays.IsDefaultOrEmpty || delays[0] < 0 || delays.Zip(delays.Skip(1), (a, b) => b < a).Any(x => x))
            {
                issues.Add($"{SupportConfigKeys.MemoryDelaysMs}: must be a non-empty non-decreasing list of non-negative numbers");
            }
        }

        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return new SupportConfig
        {
            DownAfterCorrectInRow = down,
            UpAfterProcessErrorsInRow = up,
            MaxDownStepsPerSession = maxDown,
            MemoryDelaysMs = delays,
            FormForCorrect = forms.ToImmutable(),
        };
    }
}

internal static class SupportRead
{
    internal static T Read<T>(List<string> issues, string key, Func<T> read)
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
