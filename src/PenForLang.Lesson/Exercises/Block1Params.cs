namespace PenForLang.Lesson.Exercises;

// Параметры сценариев блока 1 (ARCHITECTURE.md §5.4): числа лежат в content/exercises/params.json, в коде их нет.

/// <summary>E02 «Обводка»: число попыток (1–2; вторая — только если в первой была ошибка).</summary>
/// <param name="Attempts">Число попыток.</param>
public sealed record TraceParams(AttemptRange Attempts);

/// <summary>E03 «Копия с моделью над строкой».</summary>
/// <param name="Attempts">Число попыток.</param>
public sealed record CopyParams(AttemptRange Attempts);

/// <summary>E07 «Звук → буква».</summary>
/// <param name="Attempts">Число попыток письма.</param>
public sealed record SoundToLetterParams(AttemptRange Attempts);

/// <summary>E37 «Знакомство со словом».</summary>
/// <param name="AudioRepeats">Сколько раз проиграть звук слова одним голосом в начале.</param>
/// <param name="CopyAttempts">Сколько раз ребёнок копирует слово.</param>
public sealed record FirstEncounterParams(int AudioRepeats, int CopyAttempts);

/// <summary>E15 «Прочитай → напиши».</summary>
/// <param name="Attempts">Число попыток.</param>
public sealed record ReadWriteParams(AttemptRange Attempts);

/// <summary>E16 «Диктант слова»: диапазон <c>Requeue</c> после ошибки.</summary>
/// <param name="RequeueMin">Не раньше чем через столько заданий.</param>
/// <param name="RequeueMax">Не позже чем через столько заданий.</param>
public sealed record DictationParams(int RequeueMin, int RequeueMax);

/// <summary>E39 «Картинка → слово прописью».</summary>
/// <param name="FirstLetters">Показать первые n букв слова (ступень 2); 0 — не показывать.</param>
/// <param name="RequeueMin">Не раньше чем через столько заданий.</param>
/// <param name="RequeueMax">Не позже чем через столько заданий.</param>
public sealed record PictureToWordParams(int FirstLetters, int RequeueMin, int RequeueMax);

/// <summary>E14 «Чтение печатного слова».</summary>
/// <param name="OptionCount">Число вариантов (верный + дистракторы).</param>
/// <param name="RequeueMin">Не раньше чем через столько заданий.</param>
/// <param name="RequeueMax">Не позже чем через столько заданий.</param>
public sealed record ReadWordParams(int OptionCount, int RequeueMin, int RequeueMax);

/// <summary>E21 «Фраза: прочитай → напиши».</summary>
/// <param name="Attempts">Число попыток.</param>
/// <param name="Lines">Число строк письма.</param>
public sealed record PhraseCopyParams(AttemptRange Attempts, int Lines);
