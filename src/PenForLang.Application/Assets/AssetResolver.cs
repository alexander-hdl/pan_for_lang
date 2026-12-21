using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Curriculum.Pack;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Application.Assets;

/// <summary>Найденный клип.</summary>
/// <param name="ClipKey">Полный ключ клипа с суффиксом голоса (<c>word/cat#v1</c>) — так он записан в манифесте.</param>
/// <param name="File">Файл относительно <c>audio/</c>.</param>
/// <param name="Voice">Суффикс голоса (<c>v1</c>).</param>
public sealed record AudioClipRef(AudioKey ClipKey, string File, string Voice);

/// <summary>
/// Подбор клипов и картинок по контент-пакету (ARCHITECTURE.md §8.1, v1.3 D54). Ключ из стимула — без суффикса голоса;
/// манифест хранит клипы с суффиксом (<c>word/cat#v1</c>). Фиксированный голос берётся из <c>assets.minimum.wordVoice</c>.
/// Манифесты могут быть пустыми — тогда результат <c>null</c>, а не ошибка.
/// </summary>
public sealed class AssetResolver
{
    private const string VoiceKey = "assets.minimum.wordVoice";

    private readonly ContentPack _pack;
    private readonly string _fixedVoice;
    private readonly Dictionary<string, List<AudioClip>> _clipsByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PackWord> _wordsByText = new(StringComparer.Ordinal);

    /// <summary>Создаёт подборщик.</summary>
    /// <param name="pack">Контент-пакет.</param>
    /// <param name="config">Конфигурация (суффикс фиксированного голоса).</param>
    public AssetResolver(ContentPack pack, ConfigSnapshot config)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(config);
        _pack = pack;
        _fixedVoice = config.GetString(VoiceKey);
        foreach (AudioClip clip in pack.Audio?.Clips ?? [])
        {
            int hash = clip.Key.LastIndexOf('#');
            if (hash <= 0)
            {
                continue;
            }

            string baseKey = clip.Key[..hash];
            if (!_clipsByKey.TryGetValue(baseKey, out List<AudioClip>? list))
            {
                _clipsByKey[baseKey] = list = [];
            }

            list.Add(clip);
        }

        foreach (List<AudioClip> list in _clipsByKey.Values)
        {
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        }

        foreach (PackWord word in pack.Words)
        {
            _wordsByText.TryAdd(word.Text, word);
        }
    }

    /// <summary>
    /// Клип по ключу без суффикса. <see cref="VoicePolicy.Fixed"/> — голос из конфигурации (нет такого клипа — <c>null</c>, подмены нет);
    /// <see cref="VoicePolicy.Rotate"/> — один из имеющихся голосов, выбор детерминирован по <paramref name="random"/>.
    /// </summary>
    /// <returns>Клип или <c>null</c>, если клипа нет.</returns>
    public AudioClipRef? ResolveAudio(AudioKey key, VoicePolicy policy, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!_clipsByKey.TryGetValue(key.Value, out List<AudioClip>? clips) || clips.Count == 0)
        {
            return null;
        }

        AudioClip? chosen = policy switch
        {
            VoicePolicy.Fixed => clips.FirstOrDefault(c => string.Equals(VoiceOf(c), _fixedVoice, StringComparison.Ordinal)),
            _ => clips[clips.Count == 1 ? 0 : random.NextInt32(clips.Count)],
        };
        return chosen is null ? null : new AudioClipRef(new AudioKey(chosen.Key), chosen.File, VoiceOf(chosen));
    }

    /// <summary>
    /// Картинка слова: сначала <c>images</c> слова, при их отсутствии — записи роли <c>word</c> из <c>media.json</c>.
    /// Несколько файлов — выбор детерминирован по <paramref name="random"/>.
    /// </summary>
    /// <returns>Путь относительно корня контента или <c>null</c>.</returns>
    public string? ResolveImage(ItemRef word, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);
        if (!_wordsByText.TryGetValue(word.Value, out PackWord? packWord))
        {
            return null;
        }

        string[] files = [.. packWord.Images.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (files.Length == 0)
        {
            files =
            [
                .. _pack.Media.Files
                    .Where(m => m.Role == "word" && string.Equals(m.Word, packWord.Id, StringComparison.Ordinal))
                    .Select(m => m.File)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];
        }

        return files.Length == 0 ? null : files[files.Length == 1 ? 0 : random.NextInt32(files.Length)];
    }

    /// <summary>Перевод слова на язык поддержки; <c>null</c>, если слова или перевода нет.</summary>
    public string? Translation(ItemRef word, string language)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(language);
        return _wordsByText.TryGetValue(word.Value, out PackWord? w) && w.Translation.TryGetValue(language, out string? text) ? text : null;
    }

    private static string VoiceOf(AudioClip clip) => clip.Key[(clip.Key.LastIndexOf('#') + 1)..];
}
