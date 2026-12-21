namespace PenForLang.Core.Config;

/// <summary>
/// Ключи конфигурации, у которых по ARCHITECTURE.md §3.6 («Владелец каждого числа — один файл», A25) есть единственный
/// владелец-файл. Путь — точечный, без имени файла: <c>activeWords.newPerSessionMax</c>. <c>pfl validate-config</c>
/// проверяет, что каждый такой ключ существует ровно в файле-владельце.
/// </summary>
public static class ConfigKeys
{
    /// <summary>Минимальная высота высокого соединения (<c>scoring.json</c>).</summary>
    public const string JoinsHighMinHeight = "joins.highMinHeight";

    /// <summary>Порог отрыва гипотез (<c>scoring.json</c>; в V0 ключа ещё нет — появится с гипотезами).</summary>
    public const string HypLocalMargin = "hyp.localMargin";

    /// <summary>Порог уверенности (<c>scoring.json</c>; в V0 ключа ещё нет).</summary>
    public const string ConfidenceLowMargin = "confidence.lowMargin";

    /// <summary>Политика отложенных штрихов: принимаем (<c>scoring.json</c>).</summary>
    public const string DeferredAcceptTiming = "deferred.acceptTiming";

    /// <summary>Эвристики детектора отложенных (<c>scoring.json</c>; префикс, в V0 нет).</summary>
    public const string DeferredDetectorPrefix = "deferredDetector";

    /// <summary>Завершение попытки (<c>thresholds.json</c>; префикс).</summary>
    public const string CompletionPrefix = "completion";

    /// <summary>Процессные ошибки жёсткие или мягкие (<c>thresholds.json</c>; имя как в М FR-7).</summary>
    public const string ProcessErrorsHard = "processErrorsHard";

    /// <summary>Окно заглавных (<c>learner.json</c>).</summary>
    public const string StatusCapitalProcessWindow = "status.capital.processWindow";

    /// <summary>До 2 новых слов за занятие (<c>thresholds.json</c>; М §14.8).</summary>
    public const string ActiveWordsNewPerSessionMax = "activeWords.newPerSessionMax";

    /// <summary>Просроченные карточки значения (<c>thresholds.json</c>; М §8.5).</summary>
    public const string LoadAndNewMaxOverdueMeaningCards = "loadAndNew.maxOverdueMeaningCards";

    /// <summary>Интервалы коробок Leitner (<c>learner.json</c>; префикс; М §8.3).</summary>
    public const string LeitnerPrefix = "leitner";

    /// <summary>Единственные владельцы ключей, которые пересекаются между файлами: путь (или префикс) → файл, и «ключа в V0 ещё нет».</summary>
    public static IReadOnlyList<ConfigOwner> Owners { get; } =
    [
        new(JoinsHighMinHeight, "scoring", false),
        new(HypLocalMargin, "scoring", true),
        new(ConfidenceLowMargin, "scoring", true),
        new(DeferredAcceptTiming, "scoring", false),
        new(DeferredDetectorPrefix, "scoring", true),
        new(CompletionPrefix, "thresholds", false),
        new(ProcessErrorsHard, "thresholds", false),
        new(StatusCapitalProcessWindow, "learner", false),
        new(ActiveWordsNewPerSessionMax, "thresholds", false),
        new(LoadAndNewMaxOverdueMeaningCards, "thresholds", false),
        new(LeitnerPrefix, "learner", false),
    ];
}

/// <summary>Запись таблицы владельцев ключей (§3.6).</summary>
/// <param name="Key">Точечный путь или префикс (ключ и всё под ним).</param>
/// <param name="File">Имя файла-владельца без расширения.</param>
/// <param name="PendingInV0">Ключа ещё нет в файле (его добавит задача-потребитель): не ошибка, но другой файл его определять не вправе.</param>
public sealed record ConfigOwner(string Key, string File, bool PendingInV0);
