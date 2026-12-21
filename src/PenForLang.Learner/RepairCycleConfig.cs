using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>
/// Числа цикла исправления из снимка конфигурации (<c>learner.json → repairCycle</c>, М §4.5, ARCHITECTURE.md §3.6, §4.7).
/// Литералов порогов в коде нет: всё читает <see cref="FromSnapshot"/>.
/// </summary>
public sealed record RepairCycleConfig
{
    /// <summary>Префикс ключей цикла исправления.</summary>
    public const string Prefix = "learner.repairCycle";

    /// <summary>Ключ: в скольких сессиях процесс должен быть неверен при верной форме, чтобы запустить цикл.</summary>
    public const string TriggerSessionsKey = Prefix + ".triggerSessionsWithProcessError";

    /// <summary>Ключ: через сколько дней после переноса проверка под скоростью.</summary>
    public const string SpeedCheckDaysKey = Prefix + ".speedCheckAfterDays";

    /// <summary>Ключ: после какого числа безуспешных циклов ставится флаг для родителя.</summary>
    public const string FlagAfterCyclesKey = Prefix + ".flagAfterCycles";

    /// <summary>
    /// Ключ: сколько верных подряд в медленном исполнении открывают «вперемешку» (§4.7: «3 верных подряд»).
    /// Обязательный; в <c>learner.json</c> и схему его добавляет оркестратор при слиянии.
    /// </summary>
    public const string SlowCorrectInRowKey = Prefix + ".slowCorrectInRow";

    /// <summary>
    /// Ключ: наибольшее число слотов исправления в одном цикле. Обязательный; в <c>learner.json</c> и схему его добавляет оркестратор.
    /// Решение оркестратора, вопрос методисту открыт: без лимита цикл застревает на этапах без проверки скоростью.
    /// </summary>
    public const string MaxSlotsPerCycleKey = Prefix + ".maxSlotsPerCycle";

    /// <summary>Число сессий с процессной ошибкой при верной форме, запускающее цикл.</summary>
    public required int TriggerSessions { get; init; }

    /// <summary>Дней между переносом и проверкой под скоростью.</summary>
    public required int SpeedCheckAfterDays { get; init; }

    /// <summary>Флаг родителю ставится, когда безуспешных циклов стало столько.</summary>
    public required int FlagAfterCycles { get; init; }

    /// <summary>Верных подряд в медленном исполнении.</summary>
    public required int SlowCorrectInRow { get; init; }

    /// <summary>Наибольшее число слотов исправления в цикле; следующий слот засчитывает цикл безуспешным.</summary>
    public required int MaxSlotsPerCycle { get; init; }

    /// <summary>Читает числа из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа, значение другого типа или не положительное; в сообщении — все проблемы.</exception>
    public static RepairCycleConfig FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        int trigger = ReadPositive(snapshot, issues, TriggerSessionsKey);
        int days = ReadPositive(snapshot, issues, SpeedCheckDaysKey);
        int flag = ReadPositive(snapshot, issues, FlagAfterCyclesKey);
        int slow = ReadPositive(snapshot, issues, SlowCorrectInRowKey);
        int maxSlots = ReadPositive(snapshot, issues, MaxSlotsPerCycleKey);
        if (issues.Count > 0)
        {
            throw new ConfigException(issues);
        }

        return new RepairCycleConfig { TriggerSessions = trigger, SpeedCheckAfterDays = days, FlagAfterCycles = flag, SlowCorrectInRow = slow, MaxSlotsPerCycle = maxSlots };
    }

    private static int ReadPositive(ConfigSnapshot snapshot, List<string> issues, string key)
    {
        try
        {
            int value = snapshot.GetInt(key);
            if (value < 1)
            {
                issues.Add($"{key}: must be a positive integer, got {value}");
            }

            return value;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
        {
            issues.Add($"{key}: {(ex is KeyNotFoundException ? "key is missing" : ex.Message)}");
            return 0;
        }
    }
}
