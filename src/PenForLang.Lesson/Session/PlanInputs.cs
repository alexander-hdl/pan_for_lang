using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Lesson.Session;

/// <summary>Слово пакета в нейтральном виде для планировщика (Lesson не ссылается на Curriculum).</summary>
/// <param name="Id">Идентификатор слова.</param>
/// <param name="Text">Написание (латиница).</param>
/// <param name="Themes">Темы слова.</param>
/// <param name="Translation">Перевод; <c>null</c> — перевода нет.</param>
public sealed record PlanWord(string Id, string Text, IReadOnlyList<string> Themes, string? Translation);

/// <summary>Фраза пакета в нейтральном виде.</summary>
/// <param name="Id">Идентификатор фразы.</param>
/// <param name="Text">Текст фразы (латиница).</param>
public sealed record PlanPhrase(string Id, string Text);

/// <summary>Знание о букве: статус, текущий уровень опоры и дата первого знакомства.</summary>
/// <param name="Status">Статус освоения.</param>
/// <param name="Level">Текущий уровень опоры.</param>
/// <param name="FirstEncounterOn">Дата первого знакомства; <c>null</c> — неизвестна.</param>
public sealed record LetterKnowledge(MasteryStatus Status, SupportLevel Level, DateOnly? FirstEncounterOn);

/// <summary>Состояние обучения, нужное планировщику. Собирается сервисом из базы.</summary>
public sealed record PlanKnowledge
{
    /// <summary>Пустое знание: первое занятие.</summary>
    public static readonly PlanKnowledge Empty = new();

    /// <summary>Введённые буквы: ключ — буква.</summary>
    public IReadOnlyDictionary<string, LetterKnowledge> Letters { get; init; } = new Dictionary<string, LetterKnowledge>();

    /// <summary>Карточки Leitner.</summary>
    public IReadOnlyList<CardState> Cards { get; init; } = [];

    /// <summary>Введённые слова: идентификатор слова → дата знакомства.</summary>
    public IReadOnlyDictionary<string, DateOnly> IntroducedWords { get; init; } = new Dictionary<string, DateOnly>();

    /// <summary>Фразы, уже выполненные ребёнком.</summary>
    public IReadOnlySet<string> DonePhrases { get; init; } = new HashSet<string>();

    /// <summary>Недавние исходы попыток, от старых к новым.</summary>
    public IReadOnlyList<AttemptOutcome> RecentOutcomes { get; init; } = [];
}

/// <summary>Вход планировщика занятия.</summary>
public sealed record PlanningInput
{
    /// <summary>Дата занятия.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>Зерно детерминированной случайности плана.</summary>
    public required ulong Seed { get; init; }

    /// <summary>Стиль письма.</summary>
    public required StyleId Style { get; init; }

    /// <summary>Ведущая рука.</summary>
    public required Handedness Handedness { get; init; }

    /// <summary>Порядок введения букв.</summary>
    public required IReadOnlyList<string> LetterOrder { get; init; }

    /// <summary>Слова пакета.</summary>
    public required IReadOnlyList<PlanWord> Words { get; init; }

    /// <summary>Фразы пакета.</summary>
    public required IReadOnlyList<PlanPhrase> Phrases { get; init; }

    /// <summary>Знание ребёнка.</summary>
    public required PlanKnowledge Knowledge { get; init; }
}
