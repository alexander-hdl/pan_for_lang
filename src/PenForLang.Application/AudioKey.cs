namespace PenForLang.Application;

/// <summary>Ключ аудиоклипа в <c>AudioCatalog</c> (ключ → файлы по голосам, ARCHITECTURE.md §8.1).</summary>
/// <param name="Value">Текст ключа, например <c>word/cat#v1</c>.</param>
public readonly record struct AudioKey(string Value)
{
    /// <inheritdoc />
    public override string ToString() => Value;
}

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
