namespace PenForLang.Core.Config;

/// <summary>
/// Ключи конфигурации с единственным владельцем-файлом (ARCHITECTURE.md §3.6, «Владелец каждого числа — один файл», A25).
/// Ключ снимка = имя файла без расширения + точечный путь внутри файла: <c>thresholds.activeWords.newPerSessionMax</c>.
/// Здесь только ключи, которые уже есть в файлах; ожидаемые позже — во внутреннем списке <see cref="Owners"/> (<c>PendingInV0</c>).
/// </summary>
public static class ConfigKeys
{
    /// <summary>Минимальная высота высокого соединения (<c>scoring.json</c>).</summary>
    public const string JoinsHighMinHeight = "scoring.joins.highMinHeight";

    /// <summary>Политика отложенных штрихов: принимаем (<c>scoring.json</c>).</summary>
    public const string DeferredAcceptTiming = "scoring.deferred.acceptTiming";

    /// <summary>Завершение попытки (<c>thresholds.json</c>; раздел, не лист).</summary>
    public const string CompletionPrefix = "thresholds.completion";

    /// <summary>Процессные ошибки жёсткие или мягкие (<c>thresholds.json</c>; имя как в М FR-7).</summary>
    public const string ProcessErrorsHard = "thresholds.processErrorsHard";

    /// <summary>Окно заглавных (<c>learner.json</c>).</summary>
    public const string StatusCapitalProcessWindow = "learner.status.capital.processWindow";

    /// <summary>До 2 новых слов за занятие (<c>thresholds.json</c>; М §14.8).</summary>
    public const string ActiveWordsNewPerSessionMax = "thresholds.activeWords.newPerSessionMax";

    /// <summary>Просроченные карточки значения (<c>thresholds.json</c>; М §8.5).</summary>
    public const string LoadAndNewMaxOverdueMeaningCards = "thresholds.loadAndNew.maxOverdueMeaningCards";

    /// <summary>Множитель интервала ловушек (<c>thresholds.json</c>; М §8.3).</summary>
    public const string TrapIntervalMultiplierFactor = "thresholds.trapIntervalMultiplier.factor";

    /// <summary>Коробка, до первого достижения которой действует множитель ловушек (<c>thresholds.json</c>; М §8.3).</summary>
    public const string TrapIntervalMultiplierUntilBox = "thresholds.trapIntervalMultiplier.untilBox";

    /// <summary>Интервалы коробок Leitner (<c>learner.json</c>; раздел; М §8.3).</summary>
    public const string LeitnerPrefix = "learner.leitner";

    /// <summary>Таблица владельцев §3.6: в других файлах те же логические параметры появляться не вправе. Путь — внутри файла.</summary>
    internal static IReadOnlyList<ConfigOwner> Owners { get; } =
    [
        new("scoring", "joins.highMinHeight", false),
        new("scoring", "deferred.acceptTiming", false),
        new("scoring", "process", false),
        new("thresholds", "completion", false),
        new("thresholds", "processErrorsHard", false),
        new("learner", "status.capital.processWindow", false),
        new("thresholds", "activeWords.newPerSessionMax", false),
        new("thresholds", "loadAndNew.maxOverdueMeaningCards", false),
        new("learner", "leitner", false),

        // Ожидаются позже (ключей в файлах V0 ещё нет): не ошибка, но другой файл их определять не вправе.
        new("scoring", "hyp.localMargin", true),
        new("scoring", "confidence.lowMargin", true),
        new("scoring", "deferredDetector", true),
    ];
}

/// <summary>Запись таблицы владельцев ключей (§3.6).</summary>
/// <param name="File">Имя файла-владельца без расширения.</param>
/// <param name="Path">Путь внутри файла (ключ или раздел).</param>
/// <param name="PendingInV0">Ключа ещё нет в файле: сообщение уровня Info.</param>
internal sealed record ConfigOwner(string File, string Path, bool PendingInV0)
{
    /// <summary>Ключ снимка.</summary>
    public string FullKey => File + "." + Path;
}
