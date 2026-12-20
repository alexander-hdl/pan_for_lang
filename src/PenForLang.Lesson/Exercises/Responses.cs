using System.Collections.Immutable;

namespace PenForLang.Lesson.Exercises;

/// <summary>Вид варианта ответа выбора.</summary>
public enum ChoiceOptionKind
{
    /// <summary>Картинка (значение — путь).</summary>
    Picture,

    /// <summary>Текст.</summary>
    Text,

    /// <summary>Аудио (значение — ключ клипа).</summary>
    Audio,

    /// <summary>Буква.</summary>
    Letter,
}

/// <summary>Вариант ответа выбора.</summary>
/// <param name="Kind">Вид.</param>
/// <param name="Value">Путь, ключ или текст.</param>
public sealed record ChoiceOption(ChoiceOptionKind Kind, string Value);

/// <summary>Запрос выбора (<c>Choice</c>): картинки, тексты, аудио, буквы.</summary>
/// <param name="Options">Варианты.</param>
/// <param name="CorrectIndex">Индекс верного варианта в <paramref name="Options"/> до перемешивания.</param>
/// <param name="ShuffleBySeed">Перемешивать по seed задания.</param>
public sealed record ChoiceSpec(ImmutableArray<ChoiceOption> Options, int CorrectIndex, bool ShuffleBySeed);

/// <summary>Ответ на выбор.</summary>
/// <param name="SelectedIndex">Индекс выбранного варианта в исходном порядке <see cref="ChoiceSpec.Options"/>.</param>
/// <param name="LatencyMs">Латентность ответа, мс (журнал; METHODOLOGY.md D51).</param>
public sealed record ChoiceResponse(int SelectedIndex, int LatencyMs);

/// <summary>Способ ввода фишек.</summary>
public enum TileInputMode
{
    /// <summary>«Тап-тап».</summary>
    TapTap,

    /// <summary>Перетаскивание.</summary>
    Drag,
}

/// <summary>Сборка из фишек (<c>TileAssembly</c>, E13): клетки по графемам.</summary>
/// <param name="Cells">Ожидаемые графемы по клеткам.</param>
/// <param name="Tiles">Фишки, предложенные ребёнку.</param>
/// <param name="Mode">Способ ввода.</param>
public sealed record TileSpec(ImmutableArray<string> Cells, ImmutableArray<string> Tiles, TileInputMode Mode);

/// <summary>Результат сборки из фишек.</summary>
/// <param name="Placed">Фишки по клеткам; <c>null</c> — клетка пуста.</param>
public sealed record TileResponse(ImmutableArray<string?> Placed);

/// <summary>Выбор лучшей из последних попыток (<c>SelectBest</c>, E05).</summary>
/// <param name="LastAttempts">Сколько последних попыток этой сессии показать.</param>
/// <param name="CriteriaTags">Теги критериев.</param>
public sealed record SelfAssessSpec(int LastAttempts, ImmutableArray<string> CriteriaTags);

/// <summary>Ответ самооценки.</summary>
/// <param name="ChosenAttempt">Индекс выбранной попытки среди показанных.</param>
/// <param name="Tags">Выбранные теги критериев.</param>
public sealed record SelfAssessResponse(int ChosenAttempt, ImmutableArray<string> Tags);

/// <summary>Самоотметка слов листа (<c>SelfMark</c>, E34).</summary>
/// <param name="Words">Слова листа.</param>
public sealed record SelfMarkSpec(ImmutableArray<string> Words);

/// <summary>Результат самоотметки.</summary>
/// <param name="MatchedIndexes">Индексы слов, совпавших с образцом.</param>
public sealed record SelfMarkResponse(ImmutableArray<int> MatchedIndexes);

/// <summary>Подтверждение взрослого (<c>ParentConfirm</c>, E31, E35).</summary>
/// <param name="ItemKeys">Ключи пунктов («показал» и т. п.).</param>
/// <param name="RequirePin">Требуется PIN.</param>
public sealed record ConfirmSpec(ImmutableArray<string> ItemKeys, bool RequirePin);

/// <summary>Результат подтверждения.</summary>
/// <param name="Confirmed">Отметка по каждому пункту.</param>
public sealed record ConfirmResponse(ImmutableArray<bool> Confirmed);

/// <summary>Ответ «Дальше» (<c>None</c> в таблице §5.2): сценарий ждёт, пока ребёнок нажмёт кнопку.</summary>
/// <param name="ShowAgainButton">Показывать также «Покажи ещё раз» (<c>IExerciseHost.ShowAgainRequested</c>).</param>
public sealed record ContinueSpec(bool ShowAgainButton = false);
