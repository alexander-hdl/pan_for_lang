using System.Globalization;
using System.Text.Json.Nodes;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Строка таблицы слов.</summary>
/// <param name="Id">Слово.</param>
/// <param name="Translation">Перевод.</param>
/// <param name="Imageable">Слово изобразимо.</param>
/// <param name="Images">Сколько картинок есть.</param>
/// <param name="Voices">Номера голосов, для которых есть файл.</param>
public sealed record WordStatus(string Id, string Translation, bool Imageable, int Images, IReadOnlyList<int> Voices);

/// <summary>Строка таблицы звуков букв или фраз.</summary>
/// <param name="Id">Буква или идентификатор фразы.</param>
/// <param name="Caption">Звук (IPA) или текст фразы.</param>
/// <param name="Voices">Номера голосов, для которых есть файл.</param>
public sealed record ClipStatus(string Id, string Caption, IReadOnlyList<int> Voices);

/// <summary>Состояние картинок и звука пакета и выполнение минимума релиза 0.0.1.</summary>
public sealed record AssetStatusReport(
    IReadOnlyList<WordStatus> Words,
    IReadOnlyList<ClipStatus> Sounds,
    IReadOnlyList<ClipStatus> Phrases,
    int MinimumVoice)
{
    /// <summary>Слова без обязательного голоса.</summary>
    public IReadOnlyList<string> WordsMissingVoice => [.. Words.Where(w => !w.Voices.Contains(MinimumVoice)).Select(w => w.Id)];

    /// <summary>Изобразимые слова без картинки.</summary>
    public IReadOnlyList<string> WordsMissingImage => [.. Words.Where(w => w.Imageable && w.Images == 0).Select(w => w.Id)];

    /// <summary>Минимум набран: у каждого слова обязательный голос, у каждого изобразимого — картинка.</summary>
    public bool MinimumMet => WordsMissingVoice.Count == 0 && WordsMissingImage.Count == 0;

    /// <summary>Собирает состояние по манифестам. <paramref name="fileExists"/> — есть ли файл по пути от корня контента.</summary>
    public static AssetStatusReport Build(AssetPack pack, AssetsConfig config, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(fileExists);
        List<JsonObject> clips = [.. pack.Clips.OfType<JsonObject>().Where(c =>
            c["accent"]?.GetValue<string>() == AssetPack.Accent && fileExists("audio/" + c["file"]!.GetValue<string>()))];
        List<JsonObject> pictures = [.. pack.MediaFiles.OfType<JsonObject>().Where(e =>
            e["role"]?.GetValue<string>() == "word" && fileExists(e["file"]!.GetValue<string>()))];

        IReadOnlyList<int> VoicesOf(string prefix) =>
        [
            .. clips.Select(c => c["key"]!.GetValue<string>())
                .Where(k => k.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(k[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                .Select(k => int.Parse(k[prefix.Length..], CultureInfo.InvariantCulture))
                .Order(),
        ];

        int minimum = int.Parse(config.MinimumWordVoice.TrimStart('v'), CultureInfo.InvariantCulture);
        return new AssetStatusReport(
            [.. pack.Words.Select(w => new WordStatus(
                w.Id, w.Translation, w.Imageable,
                pictures.Count(e => e["word"]?.GetValue<string>() == w.Id),
                VoicesOf($"word/{w.Id}#v")))],
            [.. pack.Letters.Select(l => new ClipStatus(l.Letter, l.Phoneme is null ? "?" : "/" + l.Phoneme + "/", l.Phoneme is null ? [] : VoicesOf($"phoneme/{l.Phoneme}#v")))],
            [.. pack.Phrases.Select(p => new ClipStatus(p.Id, p.Text, VoicesOf($"phrase/{p.Id}#v")))],
            minimum);
    }

    /// <summary>Печатает таблицы и «чего не хватает» по-русски.</summary>
    public void Write(TextWriter output, bool withTables = true)
    {
        ArgumentNullException.ThrowIfNull(output);
        string F(FormattableString s) => FormattableString.Invariant(s);
        string Voices(IReadOnlyList<int> v) => v.Count == 0 ? "нет" : string.Join(" ", v.Select(n => "v" + n.ToString(CultureInfo.InvariantCulture)));

        if (withTables)
        {
            output.WriteLine("Слова");
            output.WriteLine(F($"  {"слово",-8}{"перевод",-18}{"картинка",-14}голоса"));
            foreach (WordStatus w in Words)
            {
                string picture = !w.Imageable ? "не нужна" : w.Images == 0 ? "нет" : F($"есть ({w.Images})");
                output.WriteLine(F($"  {w.Id,-8}{w.Translation,-18}{picture,-14}{Voices(w.Voices)}"));
            }

            output.WriteLine();
            output.WriteLine("Звуки букв (необязательно)");
            foreach (ClipStatus s in Sounds)
            {
                output.WriteLine(F($"  {s.Id,-8}{s.Caption,-18}{Voices(s.Voices)}"));
            }

            output.WriteLine();
            output.WriteLine("Фразы (необязательно)");
            foreach (ClipStatus p in Phrases)
            {
                output.WriteLine(F($"  {p.Id,-18}{p.Caption,-20}{Voices(p.Voices)}"));
            }

            output.WriteLine();
        }

        string voice = "v" + MinimumVoice.ToString(CultureInfo.InvariantCulture);
        int voiced = Words.Count - WordsMissingVoice.Count;
        int imageable = Words.Count(w => w.Imageable);
        int pictured = imageable - WordsMissingImage.Count;
        output.WriteLine(F($"Минимум релиза 0.0.1: голос {voice} у слов — {voiced} из {Words.Count}; картинки у изобразимых слов — {pictured} из {imageable}."));
        if (WordsMissingVoice.Count > 0)
        {
            output.WriteLine(F($"  Не хватает голоса {voice}: {string.Join(", ", WordsMissingVoice)}."));
        }

        if (WordsMissingImage.Count > 0)
        {
            output.WriteLine(F($"  Не хватает картинки: {string.Join(", ", WordsMissingImage)}."));
        }

        output.WriteLine(MinimumMet ? "Минимум набран." : "Минимум пока не набран.");
    }
}
