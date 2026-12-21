namespace PenForLang.Application;

/// <summary>
/// Канал воспроизведения.
/// TODO(T0.9a): архитектура (§8.1) называет тип <c>AudioChannel</c>, но не его значения; взяты два самых очевидных, уточнит T1.x.
/// </summary>
public enum AudioChannel
{
    /// <summary>Речь: слова, фразы, названия букв.</summary>
    Speech,

    /// <summary>Эффекты: тихие сигналы и звуки интерфейса.</summary>
    Effect,
}
