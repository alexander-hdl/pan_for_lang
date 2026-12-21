using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Пороги импорта картинок и звука: читаются из <c>content/config/assets.json</c>, в коде чисел нет.</summary>
/// <param name="ImageExtensions">Допустимые расширения картинок (без точки).</param>
/// <param name="MinSidePx">Минимальная сторона квадратной картинки.</param>
/// <param name="WarnSidePx">Сторона больше этого значения — предупреждение.</param>
/// <param name="MaxImagesPerWord">Сколько картинок у слова не больше.</param>
/// <param name="AudioExtensions">Допустимые расширения звука (без точки).</param>
/// <param name="VoicesMax">Голоса <c>v1…vN</c>.</param>
/// <param name="MinDurationMs">Короче — предупреждение (только WAV).</param>
/// <param name="MaxWordDurationMs">Длиннее для слова — предупреждение.</param>
/// <param name="MaxSoundDurationMs">Длиннее для звука буквы — предупреждение.</param>
/// <param name="MaxPhraseDurationMs">Длиннее для фразы — предупреждение.</param>
/// <param name="MinimumWordVoice">Голос, обязательный у каждого слова в минимуме релиза (<c>v1</c>).</param>
public sealed record AssetsConfig(
    ImmutableArray<string> ImageExtensions,
    int MinSidePx,
    int WarnSidePx,
    int MaxImagesPerWord,
    ImmutableArray<string> AudioExtensions,
    int VoicesMax,
    int MinDurationMs,
    int MaxWordDurationMs,
    int MaxSoundDurationMs,
    int MaxPhraseDurationMs,
    string MinimumWordVoice)
{
    /// <summary>Читает пороги из снимка конфигурации.</summary>
    public static AssetsConfig From(ConfigSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new AssetsConfig(
            s.GetStringArray("assets.images.extensions"),
            s.GetInt("assets.images.minSidePx"),
            s.GetInt("assets.images.warnSidePx"),
            s.GetInt("assets.images.maxPerWord"),
            s.GetStringArray("assets.audio.extensions"),
            s.GetInt("assets.audio.voicesMax"),
            s.GetInt("assets.audio.minDurationMs"),
            s.GetInt("assets.audio.maxDurationMs.word"),
            s.GetInt("assets.audio.maxDurationMs.sound"),
            s.GetInt("assets.audio.maxDurationMs.phrase"),
            s.GetString("assets.minimum.wordVoice"));
    }

    /// <summary>Загружает конфигурацию из <c>&lt;content&gt;/config</c>.</summary>
    /// <exception cref="ConfigException">Конфигурация неверна.</exception>
    public static AssetsConfig Load(string contentRoot) =>
        From(ConfigLoader.Load(new DirectoryContentSource(contentRoot)));
}
