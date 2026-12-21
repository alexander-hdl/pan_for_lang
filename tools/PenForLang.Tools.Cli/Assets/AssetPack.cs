using System.Text.Json.Nodes;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Слово пакета в виде, нужном импорту.</summary>
/// <param name="Id">Идентификатор (он же имя файла).</param>
/// <param name="Translation">Русский перевод (для таблиц).</param>
/// <param name="Imageable">Слово можно нарисовать (у служебных — нет).</param>
/// <param name="Node">Узел JSON слова: импорт меняет в нём массивы <c>audio</c> и <c>images</c>.</param>
/// <param name="FileIndex">Номер файла слов, в котором лежит слово.</param>
public sealed record AssetWord(string Id, string Translation, bool Imageable, JsonObject Node, int FileIndex);

/// <summary>Буква блока и её звук (фонема, выведенная из графем слов пакета).</summary>
/// <param name="Letter">Буква.</param>
/// <param name="Phoneme">Фонема (IPA) или <c>null</c>, если однозначно вывести нельзя.</param>
public sealed record AssetLetter(string Letter, string? Phoneme);

/// <summary>Фраза пакета.</summary>
/// <param name="Id">Идентификатор (имя файла).</param>
/// <param name="Text">Английский текст.</param>
/// <param name="Translation">Русский перевод.</param>
public sealed record AssetPhrase(string Id, string Text, string Translation);

/// <summary>
/// Пакет контента глазами импорта: слова, буквы блоков, фразы, манифест аудио и <c>media.json</c> как деревья JSON.
/// Читает файлы напрямую (без <c>PackLoader</c>): пакет, ещё не прошедший проверку, импорту всё равно нужен.
/// </summary>
public sealed class AssetPack
{
    /// <summary>Акцент аудио-набора, в который импортируется звук.</summary>
    public const string Accent = "en-GB";

    private readonly List<(string Path, JsonNode Root)> _wordFiles = [];

    private AssetPack(string contentRoot, string packId)
    {
        ContentRoot = contentRoot;
        PackId = packId;
        PackDirectory = Path.Combine(contentRoot, "packs", packId);
    }

    /// <summary>Корень контента.</summary>
    public string ContentRoot { get; }

    /// <summary>Идентификатор пакета.</summary>
    public string PackId { get; }

    /// <summary>Каталог пакета.</summary>
    public string PackDirectory { get; }

    /// <summary>Слова пакета в порядке файлов.</summary>
    public List<AssetWord> Words { get; } = [];

    /// <summary>Буквы всех блоков.</summary>
    public List<AssetLetter> Letters { get; } = [];

    /// <summary>Фразы пакета.</summary>
    public List<AssetPhrase> Phrases { get; } = [];

    /// <summary>Манифест аудио (<c>audio/manifest.json</c>).</summary>
    public JsonNode Manifest { get; private set; } = null!;

    /// <summary><c>media.json</c> пакета.</summary>
    public JsonNode Media { get; private set; } = null!;

    /// <summary>Путь манифеста аудио.</summary>
    public string ManifestPath => Path.Combine(ContentRoot, "audio", "manifest.json");

    /// <summary>Путь <c>media.json</c>.</summary>
    public string MediaPath => Path.Combine(PackDirectory, "media.json");

    /// <summary>Клипы манифеста.</summary>
    public JsonArray Clips => Manifest["clips"]!.AsArray();

    /// <summary>Записи <c>media.json</c>.</summary>
    public JsonArray MediaFiles => Media["files"]!.AsArray();

    /// <summary>Находит и читает пакет. <paramref name="packId"/> <c>null</c> — единственный пакет в <c>content/packs</c>.</summary>
    /// <exception cref="InvalidOperationException">Пакета нет, пакетов несколько или файл повреждён (текст — по-русски, для владельца).</exception>
    public static AssetPack Load(string contentRoot, string? packId)
    {
        string packs = Path.Combine(contentRoot, "packs");
        if (packId is null)
        {
            string[] found = Directory.Exists(packs)
                ? [.. Directory.EnumerateDirectories(packs).Where(d => File.Exists(Path.Combine(d, "pack.json"))).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal)]
                : [];
            if (found.Length != 1)
            {
                throw new InvalidOperationException(found.Length == 0
                    ? $"В «{packs}» нет пакета контента (нужен каталог с pack.json)."
                    : $"В «{packs}» несколько пакетов ({string.Join(", ", found)}): укажите нужный через --pack.");
            }

            packId = found[0];
        }

        var pack = new AssetPack(contentRoot, packId);
        if (!File.Exists(Path.Combine(pack.PackDirectory, "pack.json")))
        {
            throw new InvalidOperationException($"Нет пакета «{packId}»: не найден {Path.Combine(pack.PackDirectory, "pack.json")}.");
        }

        pack.ReadAll();
        return pack;
    }

    /// <summary>Манифест аудио и <c>media.json</c> с незаписанными изменениями записываются на диск (только если содержимое изменилось).</summary>
    /// <returns>Сколько файлов JSON переписано.</returns>
    public int Save()
    {
        int written = 0;
        foreach ((string path, JsonNode root) in _wordFiles)
        {
            written += JsonFiles.WriteIfChanged(path, root) ? 1 : 0;
        }

        written += JsonFiles.WriteIfChanged(ManifestPath, Manifest) ? 1 : 0;
        written += JsonFiles.WriteIfChanged(MediaPath, Media) ? 1 : 0;
        return written;
    }

    private void ReadAll()
    {
        string wordsDir = Path.Combine(PackDirectory, "words");
        if (Directory.Exists(wordsDir))
        {
            foreach (string file in Directory.EnumerateFiles(wordsDir, "*.json").Order(StringComparer.Ordinal))
            {
                JsonNode root = JsonFiles.Read(file);
                int index = _wordFiles.Count;
                _wordFiles.Add((file, root));
                foreach (JsonNode? w in root["words"]?.AsArray() ?? [])
                {
                    if (w is JsonObject obj && obj["id"]?.GetValue<string>() is { } id)
                    {
                        string ru = obj["translation"]?["ru"]?.GetValue<string>() ?? string.Empty;
                        bool imageable = obj["imageable"]?.GetValue<bool>() ?? true;
                        Words.Add(new AssetWord(id, ru, imageable, obj, index));
                    }
                }
            }
        }

        string blocks = Path.Combine(PackDirectory, "blocks.json");
        if (File.Exists(blocks))
        {
            foreach (JsonNode? block in JsonFiles.Read(blocks)["blocks"]?.AsArray() ?? [])
            {
                foreach (JsonNode? letter in block?["letters"]?.AsArray() ?? [])
                {
                    if (letter?["char"]?.GetValue<string>() is { } c)
                    {
                        Letters.Add(new AssetLetter(c, PhonemeOf(c)));
                    }
                }
            }
        }

        string phrases = Path.Combine(PackDirectory, "phrases.json");
        if (File.Exists(phrases))
        {
            foreach (JsonNode? p in JsonFiles.Read(phrases)["phrases"]?.AsArray() ?? [])
            {
                if (p?["id"]?.GetValue<string>() is { } id)
                {
                    Phrases.Add(new AssetPhrase(id, p["en"]?.GetValue<string>() ?? id, p["translation"]?["ru"]?.GetValue<string>() ?? string.Empty));
                }
            }
        }

        Manifest = File.Exists(ManifestPath)
            ? JsonFiles.Read(ManifestPath)
            : new JsonObject { ["schema"] = "pfl.audio-manifest/1", ["clips"] = new JsonArray() };
        Media = File.Exists(MediaPath)
            ? JsonFiles.Read(MediaPath)
            : new JsonObject { ["schema"] = "pfl.media/1", ["files"] = new JsonArray() };
    }

    /// <summary>Звук буквы: единственная фонема, которой буква читается в словах пакета.</summary>
    private string? PhonemeOf(string letter)
    {
        var phonemes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (AssetWord word in Words)
        {
            foreach (JsonNode? g in word.Node["graphemes"]?.AsArray() ?? [])
            {
                if (g?["g"]?.GetValue<string>() == letter && g["ph"]?.GetValue<string>() is { } ph)
                {
                    phonemes.Add(ph);
                }
            }
        }

        return phonemes.Count == 1 ? phonemes.Min : null;
    }
}
