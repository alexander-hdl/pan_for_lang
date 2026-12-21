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
/// Порог «достаточно отсчётов» применяет <c>CompletionPolicy</c>, здесь его нет.
/// </summary>
/// <param name="Samples">Число отсчётов в окне.</param>
/// <param name="Median">Медиана; <c>null</c>, если отсчётов нет.</param>
public sealed record PauseSummary(int Samples, TimeSpan? Median)
{
    /// <summary>Отсчётов нет.</summary>
    public static PauseSummary Empty { get; } = new(0, null);
}

/// <summary>Числа накопителя пауз из конфигурации.</summary>
public sealed record PauseLedgerConfig
{
    /// <summary>Создаёт числа накопителя.</summary>
    /// <param name="windowSamples">Сколько последних отсчётов хранится на вид (не меньше 1); старые вытесняются.</param>
    /// <param name="minPauseMs">Порог паузы внутри слова, мс (не отрицательный): более короткие промежутки не принимаются.</param>
    /// <exception cref="ArgumentOutOfRangeException">Окно меньше 1 или порог отрицательный.</exception>
    public PauseLedgerConfig(int windowSamples, int minPauseMs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(windowSamples, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(minPauseMs);
        WindowSamples = windowSamples;
        MinPauseMs = minPauseMs;
    }

    /// <summary>Сколько последних отсчётов хранится на вид; старые вытесняются.</summary>
    public int WindowSamples { get; }

    /// <summary>Порог паузы внутри слова, мс: более короткие промежутки не принимаются.</summary>
    public int MinPauseMs { get; }

    /// <summary>Читает числа из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, неверный тип или значение вне диапазона; в сообщении — все проблемы.</exception>
    public static PauseLedgerConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        int window = SupportRead.Read(issues, SupportConfigKeys.PauseStatsWindowSamples, () => snapshot.GetInt(SupportConfigKeys.PauseStatsWindowSamples));
        int min = SupportRead.Read(issues, SupportConfigKeys.PauseInsideWordMs, () => snapshot.GetInt(SupportConfigKeys.PauseInsideWordMs));
        if (issues.Count == 0)
        {
            if (window < 1)
            {
                issues.Add($"{SupportConfigKeys.PauseStatsWindowSamples}: must be at least 1");
            }

            if (min < 0)
            {
                issues.Add($"{SupportConfigKeys.PauseInsideWordMs}: must not be negative");
            }
        }

        return issues.Count > 0 ? throw new ConfigException(issues) : new PauseLedgerConfig(window, min);
    }
}

/// <summary>
/// Накопитель пауз между штрихами по видам упражнений: неизменяемая структура без часов и хранения (FR-4).
/// Хранит не больше <see cref="PauseLedgerConfig.WindowSamples"/> последних отсчётов на вид.
/// </summary>
/// <remarks>
/// Вызывающий подаёт только паузы между штрихами внутри попытки и не подаёт завершающее ожидание автозавершения
/// (время после последнего штриха до «Готово»): иначе порог автозавершения растит сам себя. Паузы короче порога паузы внутри слова
/// (<c>thresholds.pauseInsideWordMs</c>) отбрасываются.
/// </remarks>
public sealed class PauseLedger
{
    private readonly PauseLedgerConfig _config;
    private readonly ImmutableDictionary<PauseKind, ImmutableArray<int>> _samples;

    private PauseLedger(PauseLedgerConfig config, ImmutableDictionary<PauseKind, ImmutableArray<int>> samples)
    {
        _config = config;
        _samples = samples;
    }

    /// <summary>Пустой накопитель.</summary>
    public static PauseLedger Create(PauseLedgerConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new PauseLedger(config, ImmutableDictionary<PauseKind, ImmutableArray<int>>.Empty);
    }

    /// <summary>
    /// Накопитель из сохранённых отсчётов вида (например, из базы): сначала отбрасываются отсчёты короче порога паузы внутри слова,
    /// потом лишние старые сверх окна (иначе короткие вытеснили бы годные).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Отрицательный отсчёт.</exception>
    public PauseLedger Restore(PauseKind kind, IEnumerable<int> storedSamples)
    {
        ArgumentNullException.ThrowIfNull(storedSamples);
        ImmutableArray<int> stored = [.. storedSamples];
        foreach (int p in stored)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(p, nameof(storedSamples));
        }

        ImmutableArray<int> accepted = [.. stored.Where(p => p >= _config.MinPauseMs)];
        return new PauseLedger(_config, _samples.SetItem(kind, Trim(accepted)));
    }

    /// <summary>Текущие отсчёты окна вида, от старых к новым (для сохранения).</summary>
    public ImmutableArray<int> Samples(PauseKind kind) => _samples.GetValueOrDefault(kind, ImmutableArray<int>.Empty);

    /// <summary>Добавляет паузы вида <paramref name="kind"/> (короче порога — отбрасывает); исходный накопитель не меняется.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Отрицательная пауза.</exception>
    public PauseLedger Add(PauseKind kind, IEnumerable<int> pausesMs)
    {
        ArgumentNullException.ThrowIfNull(pausesMs);
        ImmutableArray<int> all = [.. pausesMs];
        foreach (int p in all)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(p, nameof(pausesMs));
        }

        ImmutableArray<int> accepted = [.. all.Where(p => p >= _config.MinPauseMs)];
        return accepted.IsEmpty ? this : new PauseLedger(_config, _samples.SetItem(kind, Trim(Samples(kind).AddRange(accepted))));
    }

    /// <summary>Число отсчётов и медиана вида; чётное число отсчётов — среднее двух средних.</summary>
    public PauseSummary Summary(PauseKind kind)
    {
        ImmutableArray<int> all = Samples(kind);
        if (all.IsEmpty)
        {
            return PauseSummary.Empty;
        }

        int[] sorted = [.. all.OrderBy(x => x)];
        int mid = sorted.Length / 2;
        double median = sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + (double)sorted[mid]) / 2;
        return new PauseSummary(sorted.Length, TimeSpan.FromMilliseconds(median));
    }

    private ImmutableArray<int> Trim(ImmutableArray<int> all) =>
        all.Length <= _config.WindowSamples ? all : all.RemoveRange(0, all.Length - _config.WindowSamples);
}
