using PenForLang.Core;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Application.Assets;

/// <summary>Итог воспроизведения стимула <see cref="PlayAudio"/>.</summary>
/// <param name="Played">Ключи клипов (с голосом), которые проиграны.</param>
/// <param name="Missing">Ресурсы, которых не нашлось или которые не удалось проиграть.</param>
public sealed record PlaybackResult(IReadOnlyList<AudioKey> Played, IReadOnlyList<MissingAsset> Missing);

/// <summary>
/// Воспроизведение стимула <see cref="PlayAudio"/>: подбирает клип каждому ключу (<see cref="AssetResolver"/>) и играет найденные
/// через <see cref="IAudioService"/> по порядку. Ненайденный клип пишется в <see cref="IAssetLog"/> и пропускается: занятие не падает.
/// Вызывает адаптер хоста в интерфейсе. Клип передаётся плееру под полным ключом (<c>word/cat#v1</c>): голос уже выбран.
/// </summary>
public sealed class AudioPlayback
{
    private readonly AssetResolver _resolver;
    private readonly IAudioService _audio;
    private readonly IAssetLog? _log;

    /// <summary>Создаёт воспроизведение.</summary>
    public AudioPlayback(AssetResolver resolver, IAudioService audio, IAssetLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(audio);
        _resolver = resolver;
        _audio = audio;
        _log = log;
    }

    /// <summary>Играет стимул; <paramref name="seed"/> — зерно задания (ротация голосов).</summary>
    /// <exception cref="OperationCanceledException">Отмена: единственное, что пробрасывается.</exception>
    public async Task<PlaybackResult> PlayAsync(PlayAudio stimulus, ulong seed, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stimulus);
        var random = new Pcg32(seed);
        var played = new List<AudioKey>();
        var missing = new List<MissingAsset>();
        foreach (AudioKey key in stimulus.Keys)
        {
            ct.ThrowIfCancellationRequested();
            AudioClipRef? clip = _resolver.ResolveAudio(key, stimulus.Voice, random);
            if (clip is null)
            {
                Report(missing, new MissingAsset(MissingAssetKinds.Audio, key.Value));
                continue;
            }

            try
            {
                await _audio.PlayAsync(clip.ClipKey, AudioChannel.Speech, ct).ConfigureAwait(false);
                played.Add(clip.ClipKey);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Плеер не смог проиграть файл: для занятия это то же самое, что отсутствующий клип.
                Report(missing, new MissingAsset(MissingAssetKinds.Audio, key.Value));
            }
        }

        return new PlaybackResult(played, missing);
    }

    private void Report(List<MissingAsset> missing, MissingAsset asset)
    {
        missing.Add(asset);
        _log?.Missing(asset);
    }
}
