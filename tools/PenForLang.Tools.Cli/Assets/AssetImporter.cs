using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Серьёзность замечания импорта.</summary>
public enum AssetSeverity
{
    /// <summary>Предупреждение: файл импортируется.</summary>
    Warning,

    /// <summary>Ошибка: файл не импортируется.</summary>
    Error,
}

/// <summary>Замечание к файлу папки приёма (текст — по-русски, для владельца).</summary>
/// <param name="Severity">Серьёзность.</param>
/// <param name="File">Путь файла относительно папки приёма.</param>
/// <param name="Message">Что не так.</param>
public sealed record AssetDiagnostic(AssetSeverity Severity, string File, string Message);

/// <summary>Итог импорта.</summary>
/// <param name="New">Новых файлов.</param>
/// <param name="Replaced">Заменённых (файл или хеш изменились).</param>
/// <param name="Unchanged">Без изменений.</param>
/// <param name="Diagnostics">Ошибки и предупреждения.</param>
/// <param name="Log">Строки «что сделано» по каждому принятому файлу.</param>
public sealed record AssetImportReport(int New, int Replaced, int Unchanged, IReadOnlyList<AssetDiagnostic> Diagnostics, IReadOnlyList<string> Log)
{
    /// <summary>Сколько файлов отвергнуто.</summary>
    public int Errors => Diagnostics.Count(d => d.Severity == AssetSeverity.Error);

    /// <summary>Сколько предупреждений.</summary>
    public int Warnings => Diagnostics.Count(d => d.Severity == AssetSeverity.Warning);
}

/// <summary>
/// Импорт из папки приёма (<c>content/inbox</c>) в контент: проверяет файлы, копирует их в <c>content/media</c> и
/// <c>content/audio/clips</c>, ведёт манифест аудио и <c>media.json</c>, обновляет массивы <c>audio</c> и <c>images</c> слов.
/// Идемпотентен; файлы, которых нет в папке приёма, не трогает.
/// </summary>
public static partial class AssetImporter
{
    private const string ReadmeName = "README.md";

    /// <summary>Выполняет импорт. Записывает файлы, только если <paramref name="dryRun"/> равен <c>false</c>.</summary>
    /// <param name="pack">Пакет (изменяется в памяти; на диск — <see cref="AssetPack.Save"/> при <c>dryRun = false</c>).</param>
    /// <param name="config">Пороги.</param>
    /// <param name="inbox">Папка приёма.</param>
    /// <param name="dryRun">Ничего не писать.</param>
    /// <param name="today">Дата для <c>retrievedOn</c> новых записей <c>media.json</c>.</param>
    public static AssetImportReport Run(AssetPack pack, AssetsConfig config, string inbox, bool dryRun, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(config);
        var diagnostics = new List<AssetDiagnostic>();
        var log = new List<string>();
        int added = 0, replaced = 0, unchanged = 0;
        var slots = new Dictionary<string, string>(StringComparer.Ordinal);
        var touchedWords = new HashSet<string>(StringComparer.Ordinal);

        foreach (string relative in Scan(inbox))
        {
            Item? item = Classify(pack, config, inbox, relative, diagnostics);
            if (item is null)
            {
                continue;
            }

            if (slots.TryGetValue(item.Slot, out string? first))
            {
                diagnostics.Add(new(AssetSeverity.Error, relative, $"второй файл для того же места (уже есть «{first}»): оставьте один."));
                continue;
            }

            slots[item.Slot] = relative;
            switch (Apply(pack, item, dryRun, today))
            {
                case Outcome.New:
                    added++;
                    log.Add($"импортировано: {relative} → {item.Target}");
                    break;
                case Outcome.Replaced:
                    replaced++;
                    log.Add($"заменено: {relative} → {item.Target}");
                    break;
                default:
                    unchanged++;
                    break;
            }

            if (item.WordId is { } word)
            {
                touchedWords.Add(word);
            }
        }

        SortEntries(pack);
        foreach (string id in touchedWords)
        {
            UpdateWordArrays(pack, id);
        }

        if (!dryRun)
        {
            pack.Save();
        }

        return new AssetImportReport(added, replaced, unchanged, diagnostics, log);
    }

    private enum Outcome
    {
        New,
        Replaced,
        Unchanged,
    }

    /// <summary>Принятый к импорту файл.</summary>
    private sealed record Item(
        string Slot, string SourcePath, string Kind, string Id, int Number, string Extension, string Target, string Key,
        byte[] Bytes, int? DurationMs, string? WordId);

    private static IEnumerable<string> Scan(string inbox)
    {
        if (!Directory.Exists(inbox))
        {
            return [];
        }

        return Directory.EnumerateFiles(inbox, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(inbox, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
    }

    private static Item? Classify(AssetPack pack, AssetsConfig config, string inbox, string relative, List<AssetDiagnostic> diagnostics)
    {
        string[] parts = relative.Split('/');
        string name = parts[^1];
        if (relative == ReadmeName || name.StartsWith('.'))
        {
            return null;
        }

        void Error(string message) => diagnostics.Add(new(AssetSeverity.Error, relative, message));
        void Warn(string message) => diagnostics.Add(new(AssetSeverity.Warning, relative, message));

        bool image = parts.Length == 2 && parts[0] == "images";
        bool audio = parts.Length == 3 && parts[0] == "audio" && parts[1] is "word" or "sound" or "phrase";
        if (!image && !audio)
        {
            Warn("файл лежит не там, где его ждёт импорт (images/…, audio/word|sound|phrase/…): пропущен.");
            return null;
        }

        string extension = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        string stem = Path.GetFileNameWithoutExtension(name);
        ImmutableExt allowed = image ? new(config.ImageExtensions) : new(config.AudioExtensions);
        if (!allowed.Contains(extension))
        {
            Error($"расширение «.{extension}» не подходит; допустимо: {string.Join(", ", allowed.Values.Select(e => "." + e))}.");
            return null;
        }

        string kind = image ? "image" : parts[1];
        string id;
        int number;
        string slot;
        string target;
        string key = string.Empty;
        string? wordId = null;
        if (image)
        {
            Match m = ImageName().Match(stem);
            if (!m.Success)
            {
                Error("имя картинки должно быть «слово.png» или «слово-2.png» (строчные латинские буквы).");
                return null;
            }

            id = m.Groups["id"].Value;
            number = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : 1;
            AssetWord? word = pack.Words.FirstOrDefault(w => w.Id == id);
            if (word is null)
            {
                Error($"в пакете нет слова «{id}»: проверьте имя по таблице в README.");
                return null;
            }

            if (!word.Imageable)
            {
                Error($"«{id}» — служебное слово, картинку к нему нарисовать нельзя.");
                return null;
            }

            if (m.Groups["n"].Success && (number < 2 || number > config.MaxImagesPerWord))
            {
                Error($"номер картинки должен быть от 2 до {config.MaxImagesPerWord} (первая — без номера).");
                return null;
            }

            slot = $"image/{id}/{number.ToString(CultureInfo.InvariantCulture)}";
            target = $"media/words/{id}{(number > 1 ? "-" + number.ToString(CultureInfo.InvariantCulture) : string.Empty)}.{extension}";
            wordId = id;
        }
        else
        {
            Match m = AudioName().Match(stem);
            if (!m.Success)
            {
                Error("имя звука должно быть «имя.v1.wav» (голос v1, v2 или v3 перед расширением).");
                return null;
            }

            id = m.Groups["id"].Value;
            number = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            if (number < 1 || number > config.VoicesMax)
            {
                Error($"голос v{number.ToString(CultureInfo.InvariantCulture)} не предусмотрен: допустимы v1…v{config.VoicesMax.ToString(CultureInfo.InvariantCulture)}.");
                return null;
            }

            string v = number.ToString(CultureInfo.InvariantCulture);
            switch (kind)
            {
                case "word":
                    if (pack.Words.All(w => w.Id != id))
                    {
                        Error($"в пакете нет слова «{id}»: проверьте имя по таблице в README.");
                        return null;
                    }

                    key = $"word/{id}#v{v}";
                    wordId = id;
                    break;
                case "sound":
                    AssetLetter? letter = pack.Letters.FirstOrDefault(l => l.Letter == id);
                    if (letter is null)
                    {
                        Error($"«{id}» — не буква пакета (a i t n d s).");
                        return null;
                    }

                    if (letter.Phoneme is null)
                    {
                        Error($"для буквы «{id}» в словах пакета нет единственного звука: импортировать нечему.");
                        return null;
                    }

                    key = $"phoneme/{letter.Phoneme}#v{v}";
                    break;
                default:
                    if (pack.Phrases.All(p => p.Id != id))
                    {
                        Error($"в пакете нет фразы «{id}»: проверьте имя по таблице в README.");
                        return null;
                    }

                    key = $"phrase/{id}#v{v}";
                    break;
            }

            slot = $"{kind}/{id}/{v}";
            target = $"audio/clips/{AssetPack.Accent}/{kind}/{id}.v{v}.{extension}";
        }

        byte[] bytes = File.ReadAllBytes(Path.Combine(inbox, relative));
        if (bytes.Length == 0)
        {
            Error("файл пустой.");
            return null;
        }

        string? expected = MediaProbe.FormatOfExtension(extension);
        string? actual = MediaProbe.DetectFormat(bytes);
        if (expected != actual)
        {
            Error($"содержимое не похоже на «.{extension}» (сигнатура файла другая): возможно, файл переименован вместо конвертации.");
            return null;
        }

        int? duration = null;
        if (image)
        {
            bool ok = expected == "png"
                ? MediaProbe.TryReadPngSize(bytes, out int w, out int h)
                : MediaProbe.TryReadJpegSize(bytes, out w, out h);
            if (!ok)
            {
                Error("не удалось прочитать размер картинки: файл повреждён.");
                return null;
            }

            if (w != h)
            {
                Error($"картинка не квадратная ({w}×{h}): нужен квадрат.");
                return null;
            }

            if (w < config.MinSidePx)
            {
                Error($"картинка мала ({w}×{h}): нужно от {config.MinSidePx}×{config.MinSidePx}.");
                return null;
            }

            if (w > config.WarnSidePx)
            {
                Warn($"картинка {w}×{h} больше {config.WarnSidePx}: принята как есть (программа её не уменьшает), файл будет тяжёлым.");
            }
        }
        else if (expected == "wav")
        {
            if (!MediaProbe.TryReadWavDurationMs(bytes, out int ms))
            {
                Error("не удалось прочитать заголовок WAV: файл повреждён.");
                return null;
            }

            duration = ms;
            int max = kind switch { "word" => config.MaxWordDurationMs, "sound" => config.MaxSoundDurationMs, _ => config.MaxPhraseDurationMs };
            if (ms < config.MinDurationMs)
            {
                Warn($"слишком короткий ({ms} мс; меньше {config.MinDurationMs} мс): проверьте, что звук не обрезан.");
            }
            else if (ms > max)
            {
                Warn($"слишком длинный ({ms} мс; больше {max} мс): проверьте тишину в конце файла.");
            }
        }

        return new Item(slot, relative, kind, id, number, extension, target, key, bytes, duration, wordId);
    }

    private static Outcome Apply(AssetPack pack, Item item, bool dryRun, DateOnly today)
    {
        string sha = Convert.ToHexStringLower(SHA256.HashData(item.Bytes));
        string targetPath = Path.Combine(pack.ContentRoot, item.Target.Replace('/', Path.DirectorySeparatorChar));
        bool isImage = item.Kind == "image";
        string manifestFile = isImage ? item.Target : item.Target["audio/".Length..];

        JsonArray array = isImage ? pack.MediaFiles : pack.Clips;
        JsonObject? existing = array.OfType<JsonObject>().FirstOrDefault(e => isImage
            ? e["role"]?.GetValue<string>() == "word" && e["word"]?.GetValue<string>() == item.Id && SlotOf(e["file"]!.GetValue<string>()) == item.Number
            : e["key"]?.GetValue<string>() == item.Key && e["accent"]?.GetValue<string>() == AssetPack.Accent);

        JsonObject entry = isImage
            ? new JsonObject
            {
                ["file"] = item.Target,
                ["role"] = "word",
                ["word"] = item.Id,
                ["sha256"] = sha,
                ["origin"] = "manual",
                ["license"] = "own",
                ["attribution"] = null,
                ["retrievedOn"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["pickedBy"] = "human",
            }
            : AudioEntry(item, manifestFile, sha);

        bool fileSame = File.Exists(targetPath) && SHA256.HashData(File.ReadAllBytes(targetPath)).AsSpan().SequenceEqual(SHA256.HashData(item.Bytes));
        if (existing is not null)
        {
            JsonObject comparable = (JsonObject)entry.DeepClone();
            if (isImage && existing["retrievedOn"] is { } kept)
            {
                comparable["retrievedOn"] = kept.DeepClone();
            }

            if (fileSame && JsonFiles.Serialize(comparable) == JsonFiles.Serialize(existing))
            {
                return Outcome.Unchanged;
            }
        }

        if (!dryRun)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            File.WriteAllBytes(targetPath, item.Bytes);
        }

        if (existing is not null)
        {
            string oldFile = existing["file"]!.GetValue<string>();
            string oldRel = isImage ? oldFile : "audio/" + oldFile;
            if (!string.Equals(oldRel, item.Target, StringComparison.Ordinal) && !dryRun)
            {
                string oldPath = Path.Combine(pack.ContentRoot, oldRel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(oldPath))
                {
                    File.Delete(oldPath);
                }
            }

            array.Remove(existing);
        }

        array.Add(entry);
        return existing is null ? Outcome.New : Outcome.Replaced;
    }

    private static JsonObject AudioEntry(Item item, string manifestFile, string sha)
    {
        var entry = new JsonObject
        {
            ["key"] = item.Key,
            ["file"] = manifestFile,
            ["accent"] = AssetPack.Accent,
            ["lang"] = AssetPack.Accent,
            ["voice"] = "v" + item.Number.ToString(CultureInfo.InvariantCulture),
            ["kind"] = item.Kind == "sound" ? "phoneme" : item.Kind,
        };
        if (item.DurationMs is { } ms)
        {
            entry["durationMs"] = ms;
        }

        entry["sha256"] = sha;
        entry["source"] = "owner-generated";
        entry["license"] = "own";
        return entry;
    }

    /// <summary>Номер картинки по имени файла: <c>media/words/ant.png</c> — 1, <c>ant-2.png</c> — 2.</summary>
    internal static int SlotOf(string mediaFile)
    {
        string stem = Path.GetFileNameWithoutExtension(mediaFile);
        int dash = stem.LastIndexOf('-');
        return dash >= 0 && int.TryParse(stem[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 1;
    }

    private static void SortEntries(AssetPack pack)
    {
        pack.Manifest["clips"] = Sorted(pack.Clips, e => e["key"]!.GetValue<string>() + "|" + e["accent"]!.GetValue<string>());
        pack.Media["files"] = Sorted(pack.MediaFiles, e => e["file"]!.GetValue<string>());
    }

    private static JsonArray Sorted(JsonArray source, Func<JsonObject, string> key)
    {
        var result = new JsonArray();
        foreach (JsonObject e in source.OfType<JsonObject>().OrderBy(key, StringComparer.Ordinal).ToList())
        {
            result.Add(e.DeepClone());
        }

        return result;
    }

    private static void UpdateWordArrays(AssetPack pack, string id)
    {
        AssetWord word = pack.Words.First(w => w.Id == id);
        string prefix = $"word/{id}#v";
        string[] audio =
        [
            .. pack.Clips.OfType<JsonObject>()
                .Where(c => c["accent"]?.GetValue<string>() == AssetPack.Accent && c["key"]!.GetValue<string>().StartsWith(prefix, StringComparison.Ordinal))
                .Select(c => c["key"]!.GetValue<string>())
                .OrderBy(k => int.Parse(k[prefix.Length..], CultureInfo.InvariantCulture)),
        ];
        string[] images =
        [
            .. pack.MediaFiles.OfType<JsonObject>()
                .Where(e => e["role"]?.GetValue<string>() == "word" && e["word"]?.GetValue<string>() == id)
                .Select(e => e["file"]!.GetValue<string>())
                .OrderBy(SlotOf),
        ];
        if (audio.Length > 0)
        {
            word.Node["audio"] = new JsonArray([.. audio.Select(a => (JsonNode)JsonValue.Create(a)!)]);
        }

        if (images.Length > 0)
        {
            word.Node["images"] = new JsonArray([.. images.Select(a => (JsonNode)JsonValue.Create(a)!)]);
        }
    }

    private sealed record ImmutableExt(System.Collections.Immutable.ImmutableArray<string> Values)
    {
        public bool Contains(string extension) => Values.Contains(extension, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^(?<id>[a-z]+)(-(?<n>\d+))?$")]
    private static partial Regex ImageName();

    [GeneratedRegex(@"^(?<id>[a-z]+(-[a-z]+)*)\.v(?<n>\d+)$")]
    private static partial Regex AudioName();
}
