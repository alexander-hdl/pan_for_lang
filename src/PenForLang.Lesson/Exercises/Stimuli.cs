using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PenForLang.Lesson.Exercises;

/// <summary>Положение эталона (ARCHITECTURE.md §5.2, <c>ShowModel</c>).</summary>
public enum ModelPosition
{
    /// <summary>Над строкой, чтобы не закрывала рука (METHODOLOGY.md §4.1).</summary>
    AboveLine,

    /// <summary>Обводка под пером.</summary>
    UnderPen,

    /// <summary>Показ и скрытие.</summary>
    Flash,
}

/// <summary>Политика выбора голоса диктора (v1.3, D54).</summary>
public enum VoicePolicy
{
    /// <summary>Чередование голосов по seed (по умолчанию).</summary>
    Rotate,

    /// <summary>Один диктор на все воспроизведения (E37).</summary>
    Fixed,
}

/// <summary>Момент показа картинки (v1.3).</summary>
public enum ImageTiming
{
    /// <summary>Картинка — стимул или вопрос (E37–E39).</summary>
    AsPrompt,

    /// <summary>Картинка после ответа (E14).</summary>
    AfterAnswer,
}

/// <summary>
/// Стимул упражнения (ARCHITECTURE.md §5.2). У каждого вида — свой record.
/// TODO(T0.9a): поля видов собраны из столбца «Параметры» таблицы §5.2 в самом узком виде; полный состав уточняет T1.25.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(AnimateModel), "animateModel")]
[JsonDerivedType(typeof(ShowModel), "showModel")]
[JsonDerivedType(typeof(ShowPrinted), "showPrinted")]
[JsonDerivedType(typeof(ShowText), "showText")]
[JsonDerivedType(typeof(PlayAudio), "playAudio")]
[JsonDerivedType(typeof(ShowImage), "showImage")]
[JsonDerivedType(typeof(ShowContrast), "showContrast")]
[JsonDerivedType(typeof(ReplayInk), "replayInk")]
[JsonDerivedType(typeof(ShowIllustration), "showIllustration")]
public abstract record StimulusSpec;

/// <summary>Анимация эталона (<c>GlyphAnimator</c>).</summary>
/// <param name="Target">Цель: буква, пара или слово.</param>
/// <param name="Arrows">Показывать стрелки.</param>
/// <param name="Numbers">Показывать номера штрихов.</param>
/// <param name="LabelKey">Ключ словесной метки; <c>null</c> — без метки.</param>
/// <param name="HighlightJoinIndex">Индекс выделяемого соединения; <c>null</c> — без выделения.</param>
/// <param name="Slow">Замедление.</param>
public sealed record AnimateModel(ItemRef Target, bool Arrows, bool Numbers, string? LabelKey, int? HighlightJoinIndex, bool Slow) : StimulusSpec;

/// <summary>Статичный показ эталона.</summary>
/// <param name="Target">Цель.</param>
/// <param name="Position">Положение.</param>
/// <param name="DurationMs">Длительность показа, мс (для <see cref="ModelPosition.Flash"/>); значение берётся из <c>params.json</c>.</param>
/// <param name="CompareWithLast">Показать рядом с последней попыткой.</param>
public sealed record ShowModel(ItemRef Target, ModelPosition Position, int? DurationMs = null, bool CompareWithLast = false) : StimulusSpec;

/// <summary>Печатный текст стилем: буква, графема, слово, фраза или список.</summary>
/// <param name="Target">Цель.</param>
/// <param name="VisibleWhileWriting">Виден ли во время письма.</param>
/// <param name="FirstLetters">Показать только первые n букв (E39, ступень 2); часть стимула, <c>hint_used</c> не ставит (v1.3).</param>
public sealed record ShowPrinted(ItemRef Target, bool VisibleWhileWriting, int? FirstLetters = null) : StimulusSpec;

/// <summary>Мини-текст E36 (3–5 предложений) в печатном стиле.</summary>
/// <param name="Target">Мини-текст (<see cref="ItemKind.Text"/>).</param>
public sealed record ShowText(ItemRef Target) : StimulusSpec;

/// <summary>Воспроизведение аудио (<c>IAudioService</c>).</summary>
/// <param name="Keys">Ключи клипов.</param>
/// <param name="Voice">Политика голоса (v1.3, D54).</param>
/// <param name="ReplayButton">Кнопка «ещё раз».</param>
public sealed record PlayAudio(ImmutableArray<string> Keys, VoicePolicy Voice = VoicePolicy.Rotate, bool ReplayButton = false) : StimulusSpec;

/// <summary>Картинка слова.</summary>
/// <param name="ImagePath">Относительный путь картинки в контент-пакете.</param>
/// <param name="When">Когда показать (v1.3).</param>
/// <param name="Caption">Подпись — перевод; <c>null</c> — без подписи (v1.3).</param>
public sealed record ShowImage(string ImagePath, ImageTiming When, string? Caption = null) : StimulusSpec;

/// <summary>Контраст: перечёркнутая русская буква (<c>ru-propis</c>) + латинская + звук.</summary>
/// <param name="Russian">Русская буква-ловушка.</param>
/// <param name="Latin">Латинская буква.</param>
/// <param name="SoundKey">Ключ звука; <c>null</c> — без звука.</param>
public sealed record ShowContrast(string Russian, string Latin, string? SoundKey) : StimulusSpec;

/// <summary>Повтор попыток ребёнка <b>из текущей сессии</b> (без согласия — только чернила этой сессии).</summary>
/// <param name="Slow">Замедление.</param>
/// <param name="WithModelAnimation">Рядом анимация эталона.</param>
/// <param name="HighlightDifferences">Подсветка расхождений.</param>
public sealed record ReplayInk(bool Slow, bool WithModelAnimation, bool HighlightDifferences) : StimulusSpec;

/// <summary>Заготовленная иллюстрация (типичная ошибка на эталоне, рисунок карточки звука).</summary>
/// <param name="IllustrationId">Идентификатор иллюстрации в контент-пакете.</param>
public sealed record ShowIllustration(string IllustrationId) : StimulusSpec;
