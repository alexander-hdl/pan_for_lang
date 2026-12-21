using System.Collections.Immutable;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>Правило возврата коробки при ошибке (<c>learner.leitner.lapseBox</c> / <c>meaningLapseBox</c>, М §8.3, §14.4).</summary>
/// <param name="Default">Коробка возврата по умолчанию.</param>
/// <param name="FromBoxAtLeast">Начиная с какой коробки действует «глубокий» возврат.</param>
/// <param name="ToBox">Коробка «глубокого» возврата.</param>
public sealed record LapseRule(int Default, int FromBoxAtLeast, int ToBox)
{
    /// <summary>Коробка после ошибки на карточке из коробки <paramref name="box"/>.</summary>
    public int Resolve(int box) => box >= FromBoxAtLeast ? ToBox : Default;
}

/// <summary>Окно повторного показа внутри занятия: через столько заданий (<c>leitner.box0.requeueAfterTasks</c>, М §8.3, §8.4 п. 8).</summary>
/// <param name="MinTasks">Не раньше чем через столько заданий.</param>
/// <param name="MaxTasks">Не позже чем через столько заданий.</param>
public readonly record struct RequeueWindow(int MinTasks, int MaxTasks);

/// <summary>
/// Числа Leitner из снимка конфигурации (<c>learner.json → leitner</c> и <c>thresholds.json → trapIntervalMultiplier</c>, ARCHITECTURE.md §3.6).
/// Литералов интервалов в коде нет: всё читает <see cref="FromSnapshot"/>.
/// </summary>
public sealed record LeitnerConfig
{
    /// <summary>Наибольшая коробка обычной карточки (без значения слова): шестая — «30 дней и более».</summary>
    public const int MaxRegularBox = 6;

    /// <summary>Наибольшая коробка карточки значения слова (М §8.3, D56).</summary>
    public const int MaxMeaningBox = 8;

    /// <summary>Интервалы в днях по коробкам 2–8 (индекс — номер коробки; 0 и 1 — не определены).</summary>
    public required ImmutableArray<int> IntervalDays { get; init; }

    /// <summary>Возврат при ошибке: обычные карточки.</summary>
    public required LapseRule Lapse { get; init; }

    /// <summary>Возврат при ошибке: карточка значения слова.</summary>
    public required LapseRule MeaningLapse { get; init; }

    /// <summary>Повторный показ внутри занятия для коробки 0 и после ошибки.</summary>
    public required RequeueWindow Requeue { get; init; }

    /// <summary>Коробка 0 показывается ещё раз в конце занятия.</summary>
    public required bool Box0AlsoAtSessionEnd { get; init; }

    /// <summary>Множитель интервала ловушек.</summary>
    public required double TrapFactor { get; init; }

    /// <summary>Множитель действует, пока карточка не достигла этой коробки.</summary>
    public required int TrapUntilBox { get; init; }

    /// <summary>Наибольшая коробка для вида карточки: 8 у значения слова, 6 у остальных.</summary>
    public static int MaxBoxFor(CardKind kind) => kind == CardKind.RecallMeaningWord ? MaxMeaningBox : MaxRegularBox;

    /// <summary>Читает числа из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, значение другого типа или противоречивое; в сообщении — все найденные проблемы.</exception>
    public static LeitnerConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        string p = ConfigKeys.LeitnerPrefix + ".";

        // Единственная форма коробки 1, которую умеет код: «следующая сессия».
        string? box1 = Read(issues, p + "box1", () => snapshot.GetString(p + "box1"));
        if (box1 is not null && box1 != "nextSession")
        {
            issues.Add($"{p}box1: unsupported value '{box1}', only 'nextSession' is implemented");
        }

        var days = new int[MaxMeaningBox + 1];
        for (int box = 2; box <= MaxMeaningBox; box++)
        {
            string key = p + (box <= MaxRegularBox ? "intervalsDays." : "meaningExtraIntervalsDays.") + box;
            days[box] = Read(issues, key, () => snapshot.GetInt(key));
        }

        if (issues.Count == 0)
        {
            for (int box = 2; box <= MaxMeaningBox; box++)
            {
                if (days[box] < 1 || (box > 2 && days[box] < days[box - 1]))
                {
                    issues.Add($"{p}intervalsDays: interval of box {box} ({days[box]}) must be positive and not less than the previous box");
                }
            }
        }

        ImmutableArray<int> requeue = Read(issues, p + "box0.requeueAfterTasks", () => snapshot.GetIntArray(p + "box0.requeueAfterTasks"));
        if (!requeue.IsDefault && (requeue.Length != 2 || requeue[0] < 1 || requeue[1] < requeue[0]))
        {
            issues.Add($"{p}box0.requeueAfterTasks: must be [min, max] with 1 <= min <= max");
        }

        bool alsoAtEnd = Read(issues, p + "box0.alsoAtSessionEnd", () => snapshot.GetBool(p + "box0.alsoAtSessionEnd"));
        double factor = Read(issues, ConfigKeys.TrapIntervalMultiplierFactor, () => snapshot.GetDouble(ConfigKeys.TrapIntervalMultiplierFactor));
        int untilBox = Read(issues, ConfigKeys.TrapIntervalMultiplierUntilBox, () => snapshot.GetInt(ConfigKeys.TrapIntervalMultiplierUntilBox));
        if (issues.Count == 0 && !(factor > 0 && factor <= 1))
        {
            issues.Add($"{ConfigKeys.TrapIntervalMultiplierFactor}: must be in (0, 1]");
        }

        if (untilBox < 1 || untilBox > MaxMeaningBox)
        {
            issues.Add($"{ConfigKeys.TrapIntervalMultiplierUntilBox}: must be in 1..{MaxMeaningBox}");
        }

        LapseRule lapse = ReadLapse(snapshot, p + "lapseBox", issues);
        LapseRule meaningLapse = ReadLapse(snapshot, p + "meaningLapseBox", issues);
        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return new LeitnerConfig
        {
            IntervalDays = [.. days],
            Lapse = lapse,
            MeaningLapse = meaningLapse,
            Requeue = new RequeueWindow(requeue[0], requeue[1]),
            Box0AlsoAtSessionEnd = alsoAtEnd,
            TrapFactor = factor,
            TrapUntilBox = untilBox,
        };
    }

    private static LapseRule ReadLapse(ConfigSnapshot snapshot, string key, List<string> issues)
    {
        var rule = new LapseRule(
            Read(issues, key + ".default", () => snapshot.GetInt(key + ".default")),
            Read(issues, key + ".fromBoxAtLeast", () => snapshot.GetInt(key + ".fromBoxAtLeast")),
            Read(issues, key + ".toBox", () => snapshot.GetInt(key + ".toBox")));
        bool valid = rule.Default >= 0 && rule.Default <= rule.ToBox && rule.ToBox <= rule.FromBoxAtLeast
            && rule.FromBoxAtLeast >= 1 && rule.FromBoxAtLeast <= MaxMeaningBox;
        if (!valid)
        {
            issues.Add($"{key}: must satisfy 0 <= default <= toBox <= fromBoxAtLeast <= {MaxMeaningBox} (an error must not raise the box)");
        }

        return rule;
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
