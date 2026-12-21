using PenForLang.Core;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Application.Assets;

/// <summary>Картинка слова, подобранная для показа.</summary>
/// <param name="Path">Путь файла относительно корня контента; <c>null</c> — картинки нет (показывать нечего).</param>
/// <param name="Translation">Перевод для подписи, если стимул его просил и он есть; иначе <c>null</c>.</param>
public sealed record ResolvedImage(string? Path, string? Translation);

/// <summary>
/// Подбор картинки для стимула <see cref="ShowImage"/>. Нет картинки — запись <see cref="MissingAsset"/> в журнал и результат без пути;
/// перевод при этом всё равно отдаётся (подпись можно показать и без картинки). Вызывает адаптер хоста в интерфейсе.
/// </summary>
public sealed class ImagePresenter
{
    private readonly AssetResolver _resolver;
    private readonly IAssetLog? _log;
    private readonly string _language;

    /// <summary>Создаёт подборщик.</summary>
    /// <param name="resolver">Подборщик ресурсов.</param>
    /// <param name="language">Язык подписи (<c>ru</c>).</param>
    /// <param name="log">Журнал отсутствующих ресурсов; <c>null</c> — не писать.</param>
    public ImagePresenter(AssetResolver resolver, string language = "ru", IAssetLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentException.ThrowIfNullOrEmpty(language);
        _resolver = resolver;
        _language = language;
        _log = log;
    }

    /// <summary>Подбирает картинку; <paramref name="seed"/> — зерно задания.</summary>
    public ResolvedImage Resolve(ShowImage stimulus, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(stimulus);
        string? path = _resolver.ResolveImage(stimulus.Word, new Pcg32(seed));
        if (path is null)
        {
            _log?.Missing(new MissingAsset(MissingAssetKinds.Image, stimulus.Word.Value));
        }

        string? translation = stimulus.ShowTranslation ? _resolver.Translation(stimulus.Word, _language) : null;
        return new ResolvedImage(path, translation);
    }
}
