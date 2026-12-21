using PenForLang.Core;

namespace PenForLang.Core.Config;

/// <summary>Загрузка базового слоя конфигурации (<c>content/config</c>) в неизменяемый снимок.</summary>
public static class ConfigLoader
{
    /// <summary>Каталог базового слоя относительно корня контента.</summary>
    public const string DefaultDirectory = "config";

    /// <summary>
    /// Читает все файлы каталога через <paramref name="source"/>, проверяет их (<see cref="ConfigValidator"/>) и возвращает снимок.
    /// Слои 3–5 (переопределения пилота, профиль, эксперимент) накладываются поверх: <see cref="ConfigSnapshot.Overlay(IReadOnlyDictionary{string, string})"/>.
    /// </summary>
    /// <exception cref="ConfigException">Есть ошибки: все замечания уровня Error.</exception>
    public static ConfigSnapshot Load(IContentSource source, string directory = DefaultDirectory)
    {
        ConfigValidationReport report = ConfigValidator.Validate(source, directory);
        return report.Snapshot is { } snapshot && report.IsValid
            ? snapshot
            : throw new ConfigException(report.Issues.Where(i => i.Severity == ConfigIssueSeverity.Error).Select(i => i.ToString()));
    }
}
