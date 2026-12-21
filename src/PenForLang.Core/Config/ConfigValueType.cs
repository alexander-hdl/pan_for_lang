namespace PenForLang.Core.Config;

/// <summary>Ожидаемый тип значения ключа конфигурации (лист дерева JSON).</summary>
public enum ConfigValueType
{
    /// <summary>Любое число JSON.</summary>
    Number,

    /// <summary>Целое число (без дробной части и порядка).</summary>
    WholeNumber,

    /// <summary>Логическое значение.</summary>
    Boolean,

    /// <summary>Строка.</summary>
    Text,

    /// <summary>Массив чисел.</summary>
    NumberArray,

    /// <summary>Массив целых чисел.</summary>
    IntegerArray,

    /// <summary>Массив строк.</summary>
    StringArray,

    /// <summary>Массив объектов (каталоги: коды ошибок, условия эксперимента); состав объектов проверяет потребитель.</summary>
    ObjectArray,
}
