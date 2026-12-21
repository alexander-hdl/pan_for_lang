using System.Collections.Immutable;

namespace PenForLang.Core.Config;

/// <summary>Конфигурация не загружена или не прошла проверку: все найденные замечания.</summary>
public sealed class ConfigException : Exception
{
    /// <summary>Создаёт исключение со списком замечаний.</summary>
    /// <param name="issues">Тексты замечаний (с именем файла и ключа).</param>
    public ConfigException(IEnumerable<string> issues)
        : this(issues.ToImmutableArray())
    {
    }

    private ConfigException(ImmutableArray<string> issues)
        : base(issues.IsDefaultOrEmpty ? "Invalid configuration." : "Invalid configuration: " + string.Join("; ", issues))
    {
        Issues = issues.IsDefault ? ImmutableArray<string>.Empty : issues;
    }

    /// <summary>Замечания.</summary>
    public ImmutableArray<string> Issues { get; }
}
