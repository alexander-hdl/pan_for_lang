using System.Globalization;
using PenForLang.Application.Storage;

namespace PenForLang.Infrastructure.Storage;

/// <summary>Текстовые форматы §3.5: время — UTC ISO-8601, даты — <c>YYYY-MM-DD</c>; перечисления — в camelCase.</summary>
internal static class SqlFormat
{
    public static string Time(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static DateTimeOffset ParseTime(string text) =>
        DateTimeOffset.ParseExact(text, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Имя значения перечисления с маленькой первой буквой (<c>WordInner</c> → <c>wordInner</c>).</summary>
    public static string Enum<T>(T value)
        where T : struct, System.Enum
    {
        string name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static T ParseEnum<T>(string text)
        where T : struct, System.Enum =>
        System.Enum.TryParse(text, ignoreCase: true, out T value) && System.Enum.IsDefined(value)
            ? value
            : throw new StorageException($"Stored value '{text}' is not a valid {typeof(T).Name}.");
}
