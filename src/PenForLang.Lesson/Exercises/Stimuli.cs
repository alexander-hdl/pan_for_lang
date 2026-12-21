using System.Collections.Immutable;
using System.Text.Json.Serialization;
using PenForLang.Core;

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
[JsonDerivedType(typeof(StimulusSet), "set")]
public abstract record StimulusSpec;

/// <summary>
/// Составной стимул: части показываются одновременно. <c>IExerciseHost.PresentAsync</c> каждым вызовом заменяет всю область стимула,
/// поэтому одновременный показ (E01, E17, E37, E39, E40, E41) выражается одним <see cref="StimulusSet"/>, а не серией вызовов.
/// </summary>
/// <param name="Parts">Части стимула.</param>
public sealed record StimulusSet(ImmutableArray<StimulusSpec> Parts) : StimulusSpec;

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
/// <param name="Keys">Ключи клипов — без суффикса голоса: голос выбирает <paramref name="Voice"/> в <c>AudioCatalog</c>.</param>
/// <param name="Voice">Политика голоса (v1.3, D54).</param>
/// <param name="ReplayButton">Кнопка «ещё раз».</param>
public sealed record PlayAudio(ImmutableArray<AudioKey> Keys, VoicePolicy Voice = VoicePolicy.Rotate, bool ReplayButton = false) : StimulusSpec;

/// <summary>
/// Картинка слова. Контракт не несёт ни пути, ни текста: файл (из массива <c>images</c> слова, ADR-028) и перевод хост берёт из контент-пакета.
/// </summary>
/// <param name="Word">Слово (<see cref="ItemKind.Word"/>), картинку и перевод которого показать.</param>
/// <param name="When">Когда показать (v1.3).</param>
/// <param name="ShowTranslation">Показать перевод подписью (v1.3).</param>
public sealed record ShowImage(ItemRef Word, ImageTiming When, bool ShowTranslation = false) : StimulusSpec;

/// <summary>Контраст: перечёркнутая русская буква (<c>ru-propis</c>) + латинская + звук.</summary>
/// <param name="Russian">Русская буква-ловушка.</param>
/// <param name="Latin">Латинская буква.</param>
/// <param name="SoundKey">Ключ звука; <c>null</c> — без звука.</param>
public sealed record ShowContrast(string Russian, string Latin, string? SoundKey) : StimulusSpec;

/// <summary>Что показывает <see cref="ReplayInk"/>.</summary>
public enum ReplaySource
{
    /// <summary>Последние попытки этой сессии.</summary>
    LastAttempts,

    /// <summary>Попытка по текущему элементу из этой сессии.</summary>
    CurrentSessionItem,

    /// <summary>Миниатюра слова из коллекции (ADR-023).</summary>
    CollectionThumbnail,
}

/// <summary>Повтор попыток ребёнка <b>из текущей сессии</b> (без согласия — только чернила этой сессии).</summary>
/// <param name="Source">Что показывать.</param>
/// <param name="Count">Сколько попыток показать.</param>
/// <param name="Slow">Замедление.</param>
/// <param name="WithModelAnimation">Рядом анимация эталона.</param>
/// <param name="HighlightDifferences">Подсветка расхождений.</param>
public sealed record ReplayInk(ReplaySource Source, int Count, bool Slow, bool WithModelAnimation, bool HighlightDifferences) : StimulusSpec;

/// <summary>Заготовленная иллюстрация (типичная ошибка на эталоне, рисунок карточки звука).</summary>
/// <param name="IllustrationId">Идентификатор иллюстрации в контент-пакете.</param>
public sealed record ShowIllustration(string IllustrationId) : StimulusSpec;
