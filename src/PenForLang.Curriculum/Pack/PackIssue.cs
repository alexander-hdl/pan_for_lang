using System.Collections.Immutable;

namespace PenForLang.Curriculum.Pack;

/// <summary>Серьёзность замечания проверки пакета.</summary>
public enum PackIssueSeverity
{
    /// <summary>Пакет недопустим.</summary>
    Error,

    /// <summary>Подозрительно или требует внимания, но пакет допустим.</summary>
    Warning,
}

/// <summary>
/// Замечание проверки контент-пакета: стабильный код (ключ ошибки), файл, место внутри файла и сообщение
/// (английское: пользовательских строк в домене нет).
/// </summary>
/// <param name="Severity">Серьёзность.</param>
/// <param name="Code">Стабильный код (<c>word.letter.notIntroduced</c>); по нему тесты и CI отличают замечания.</param>
/// <param name="File">Файл относительно корня контента.</param>
/// <param name="Path">Место внутри файла (<c>words[3].audio[0]</c>); пусто — файл целиком.</param>
/// <param name="Message">Сообщение.</param>
public sealed record PackIssue(PackIssueSeverity Severity, string Code, string File, string Path, string Message)
{
    /// <summary>Строка вида <c>packs/x/words/block-01.json: words[3].audio[0]: сообщение [code]</c>.</summary>
    public override string ToString() =>
        Path.Length == 0 ? $"{File}: {Message} [{Code}]" : $"{File}: {Path}: {Message} [{Code}]";
}

/// <summary>Результат загрузки пакета.</summary>
/// <param name="Pack">Пакет; <c>null</c>, если есть хотя бы одна ошибка.</param>
/// <param name="Issues">Все замечания в порядке обнаружения.</param>
public sealed record PackLoadResult(ContentPack? Pack, ImmutableArray<PackIssue> Issues)
{
    /// <summary>Только ошибки.</summary>
    public IEnumerable<PackIssue> Errors => Issues.Where(i => i.Severity == PackIssueSeverity.Error);

    /// <summary>Только предупреждения.</summary>
    public IEnumerable<PackIssue> Warnings => Issues.Where(i => i.Severity == PackIssueSeverity.Warning);
}

/// <summary>Параметры загрузки и проверки пакета.</summary>
public sealed record PackLoadOptions
{
    /// <summary>Путь манифеста аудио относительно корня контента.</summary>
    public string AudioManifestPath { get; init; } = "audio/manifest.json";

    /// <summary>
    /// Сверять ли файлы клипов с манифестом аудио (наличие и <c>sha256</c>). Выключено по умолчанию: фикстуры тестов описывают клипы-заглушки без файлов.
    /// </summary>
    public bool VerifyAudioFiles { get; init; }

    /// <summary>Путь каталога кодов упражнений относительно корня контента (§5.5: <c>content/exercises/catalog.json</c>).</summary>
    public string ExerciseCatalogPath { get; init; } = "exercises/catalog.json";

    /// <summary>
    /// Коды упражнений, для которых есть сценарии (реестр появится в T1.25). <c>null</c> — сверка «каталог ↔ сценарии» пропускается,
    /// проверяется только сам каталог.
    /// </summary>
    public IReadOnlySet<string>? ScenarioCodes { get; init; }
}

/// <summary>Накопитель замечаний.</summary>
internal sealed class IssueList
{
    private readonly List<PackIssue> _items = [];

    public bool HasErrors => ErrorCount > 0;

    public int ErrorCount => _items.Count(i => i.Severity == PackIssueSeverity.Error);

    public void Error(string file, string path, string code, string message) =>
        _items.Add(new PackIssue(PackIssueSeverity.Error, code, file, path, message));

    public void Warning(string file, string path, string code, string message) =>
        _items.Add(new PackIssue(PackIssueSeverity.Warning, code, file, path, message));

    public ImmutableArray<PackIssue> ToImmutable() => [.. _items];
}
