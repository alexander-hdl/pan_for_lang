namespace PenForLang.Application.Assets;

/// <summary>Не найденный ресурс: клип или картинка, которых нет в контент-пакете (§8.1: занятие идёт дальше без него).</summary>
/// <param name="Kind">Вид ресурса: <see cref="MissingAssetKinds.Audio"/> или <see cref="MissingAssetKinds.Image"/>.</param>
/// <param name="Key">Ключ ресурса (<c>word/cat</c> для звука, слово для картинки).</param>
public sealed record MissingAsset(string Kind, string Key);

/// <summary>Значения <see cref="MissingAsset.Kind"/>.</summary>
public static class MissingAssetKinds
{
    /// <summary>Аудиоклип.</summary>
    public const string Audio = "audio";

    /// <summary>Картинка слова.</summary>
    public const string Image = "image";
}

/// <summary>Журнал отсутствующих ресурсов. Реализация не должна бросать исключений: журнал не роняет занятие.</summary>
public interface IAssetLog
{
    /// <summary>Записывает отсутствующий ресурс.</summary>
    void Missing(MissingAsset asset);
}

/// <summary>Журнал в памяти (для тестов и сводки занятия): хранит все записи по порядку.</summary>
public sealed class ListAssetLog : IAssetLog
{
    private readonly List<MissingAsset> _items = [];
    private readonly object _gate = new();

    /// <summary>Копия записей по порядку поступления.</summary>
    public IReadOnlyList<MissingAsset> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    /// <inheritdoc />
    public void Missing(MissingAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        lock (_gate)
        {
            _items.Add(asset);
        }
    }
}
