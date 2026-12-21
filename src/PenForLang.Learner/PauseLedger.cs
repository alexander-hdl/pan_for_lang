using System.Collections.Immutable;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>Вид упражнения для статистики пауз (<c>pause_stats.exercise_kind</c>, FR-4): те же виды, что различает политика завершения попытки.</summary>
public enum PauseKind
{
    /// <summary>Буква.</summary>
    Letter,

    /// <summary>Слово.</summary>
    Word,

    /// <summary>Фраза.</summary>
    Phrase,
}

/// <summary>
/// Сводка пауз одного вида. Форма совпадает с <c>PauseStats(Samples, Median)</c> из <c>Lesson</c>: <c>new PauseStats(s.Samples, s.Median)</c>.
/// </summary>
/// <param name="Samples">Число отсчётов.</param>
/// <param name="Median">Медиана; <c>null</c>, если отсчётов нет.</param>
public sealed record PauseSummary(int Samples, TimeSpan? Median)
{
    /// <summary>Отсчётов нет.</summary>
    public static PauseSummary Empty { get; } = new(0, null);
}

/// <summary>Минимум отсчётов, при котором медианой пауз можно пользоваться (<c>thresholds.completion.pauseStatsMinSamples</c>).</summary>
/// <param name="MinSamples">Минимум отсчётов.</param>
public sealed record PauseStatsConfig(int MinSamples)
{
    /// <summary>Читает число из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, неверный тип или значение меньше 1.</exception>
    public static PauseStatsConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        int min = SupportRead.Read(issues, SupportConfigKeys.PauseStatsMinSamples, () => snapshot.GetInt(SupportConfigKeys.PauseStatsMinSamples));
        if (issues.Count == 0 && min < 1)
        {
            issues.Add($"{SupportConfigKeys.PauseStatsMinSamples}: must be at least 1");
        }

        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return new PauseStatsConfig(min);
    }

    /// <summary>Достаточно ли отсчётов, чтобы доверять медиане.</summary>
    public bool IsReliable(PauseSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return summary.Median is not null && summary.Samples >= MinSamples;
    }
}

/// <summary>
/// Накопитель пауз между штрихами по видам упражнений: неизменяемая структура без часов и хранения (FR-4).
/// Пауза — длительность между отрывом и следующим касанием пера, мс; что считать паузой «внутри слова», решает вызывающий.
/// </summary>
public sealed class PauseLedger
{
    private readonly ImmutableDictionary<PauseKind, ImmutableArray<int>> _samples;

    private PauseLedger(ImmutableDictionary<PauseKind, ImmutableArray<int>> samples) => _samples = samples;

    /// <summary>Пустой накопитель.</summary>
    public static PauseLedger Empty { get; } = new(ImmutableDictionary<PauseKind, ImmutableArray<int>>.Empty);

    /// <summary>Добавляет паузы вида <paramref name="kind"/>; исходный накопитель не меняется.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Отрицательная пауза.</exception>
    public PauseLedger Add(PauseKind kind, IEnumerable<int> pausesMs)
    {
        ArgumentNullException.ThrowIfNull(pausesMs);
        ImmutableArray<int> added = [.. pausesMs];
        foreach (int p in added)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(p, nameof(pausesMs));
        }

        if (added.IsEmpty)
        {
            return this;
        }

        ImmutableArray<int> current = _samples.GetValueOrDefault(kind, ImmutableArray<int>.Empty);
        return new PauseLedger(_samples.SetItem(kind, current.AddRange(added)));
    }

    /// <summary>Число отсчётов и медиана вида; чётное число отсчётов — среднее двух средних.</summary>
    public PauseSummary Summary(PauseKind kind)
    {
        if (!_samples.TryGetValue(kind, out ImmutableArray<int> all) || all.IsEmpty)
        {
            return PauseSummary.Empty;
        }

        int[] sorted = [.. all.OrderBy(x => x)];
        int mid = sorted.Length / 2;
        double median = sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + (double)sorted[mid]) / 2;
        return new PauseSummary(sorted.Length, TimeSpan.FromMilliseconds(median));
    }
}
