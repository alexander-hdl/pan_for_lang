using PenForLang.Core;

namespace PenForLang.Application;

/// <summary>
/// Порт аудио (ARCHITECTURE.md §8.1). Реализация <c>NAudioService</c> живёт в <c>Platform.Windows</c>;
/// ротацию голосов по seed задания выполняет <c>AudioCatalog</c>.
/// </summary>
public interface IAudioService
{
    /// <summary>Проигрывает клип и завершается, когда он закончился или остановлен.</summary>
    Task PlayAsync(AudioKey key, AudioChannel channel, CancellationToken ct);

    /// <summary>Предзагружает клипы (клипы короче 10 с держатся в памяти).</summary>
    Task PreloadAsync(IReadOnlyCollection<AudioKey> keys, CancellationToken ct);

    /// <summary>Останавливает всё воспроизведение.</summary>
    void StopAll();
}
