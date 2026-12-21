using PenForLang.Core;

namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Единственное место, где сценарии строят ключи аудиоклипов (ARCHITECTURE.md §8.1). Ключ — без суффикса голоса (<c>#vN</c>):
/// голос выбирает <see cref="VoicePolicy"/> в <c>AudioCatalog</c>.
/// </summary>
public static class ExerciseAudioKeys
{
    /// <summary>Ключ звука слова: <c>word/cat</c>.</summary>
    public static AudioKey Word(string word) => new($"word/{word}");

    /// <summary>
    /// Ключ звука буквы: <c>phoneme/&lt;value&gt;</c>. Архитектура задаёт ключ фонемы как <c>phoneme/&lt;ipa&gt;</c>;
    /// сопоставление буква → IPA живёт в пакете (Curriculum), поэтому здесь используется значение цели, а <c>AudioCatalog</c>
    /// разрешает его в клип (для букв блока 1 клип фонемы лежит под ключом буквы).
    /// TODO: при появлении сопоставления буква → IPA подставлять IPA здесь, в одном месте.
    /// </summary>
    public static AudioKey LetterPhoneme(string letter) => new($"phoneme/{letter}");
}
