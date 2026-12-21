using System.Collections.Immutable;
using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Ось, к которой относится ошибка (<c>errors.json → codes[].axis</c>, М §8.3).</summary>
public enum FindingAxis
{
    /// <summary>Выбор буквы (фонология): L1–L6.</summary>
    Selection,

    /// <summary>Исполнение (моторика): P*, J*, F*.</summary>
    Execution,

    /// <summary>Замечание без оси (<c>Var</c>, <c>D4</c>).</summary>
    None,
}

/// <summary>
/// Ошибка элемента в виде, нужном сборщику фактов. <b>Временная запись до T0.9b</b>: потом её заменит выдача фасада оценщика.
/// Оценщик уже разрешил по <c>errors.json</c>, стоповая ли ошибка в этом режиме и контексте (поле <c>stop</c> каталога), —
/// сборщик каталог не читает и порогов стоповости не знает.
/// </summary>
/// <param name="Code">Код ошибки (<c>L1</c>, <c>P2</c>, <c>J1</c>…; <c>ErrorCode</c> оценщика, <c>Learner</c> на него не ссылается).</param>
/// <param name="Axis">Ось (поле <c>axis</c> каталога).</param>
/// <param name="IsStop">Стоп-ошибка в данном режиме и контексте. Лишний штрих (P4, открытый вопрос В22) передаётся как <c>IsStop = false</c>.</param>
/// <param name="IsProcess">Процессная ошибка (флаг <c>process</c> каталога): участвует в <see cref="AttemptFacts.ProcessOk"/>.</param>
public readonly record struct ErrorFinding(string Code, FindingAxis Axis, bool IsStop, bool IsProcess = false);

/// <summary>Порог формы, по которому оценивается элемент (<c>thresholds.formForCorrect</c>, М §8.5): зависит от статуса элемента (T1.20) и вида попытки.</summary>
public enum FormBand
{
    /// <summary>Изучается.</summary>
    Learning,

    /// <summary>Знакома.</summary>
    Familiar,

    /// <summary>Освоена.</summary>
    Mastered,

    /// <summary>Устойчива.</summary>
    Stable,

    /// <summary>Спринт.</summary>
    Sprint,

    /// <summary>Заглавная.</summary>
    Capital,
}

/// <summary>
/// Результат оценки одного элемента попытки: слова (цель), буквы на позиции, соединения или диграфа. <b>Временная запись до T0.9b.</b>
/// Карточка составляющей берётся из префикса <see cref="Item"/> (<c>letter/</c>, <c>capital/</c>, <c>join/</c>, <c>digraph/</c>, <c>word/</c>; формат §3.5).
/// </summary>
public sealed record ElementEvaluation
{
    /// <summary>Элемент.</summary>
    public required ItemId Item { get; init; }

    /// <summary>Ошибки элемента (у слова — все стоп-ошибки слова целиком).</summary>
    public ImmutableArray<ErrorFinding> Findings { get; init; } = [];

    /// <summary>Процесс письма оценивался для этого элемента; иначе <see cref="AttemptFacts.ProcessOk"/> остаётся <c>null</c> (соединения, диграфы, слово целиком, неуверенная сегментация).</summary>
    public bool ProcessAssessed { get; init; }

    /// <summary>Балл формы <c>form</c> 0..1 (М §9.1); <c>null</c> — не оценивался.</summary>
    public double? Form { get; init; }

    /// <summary>Порог формы; обязателен, если задан <see cref="Form"/>.</summary>
    public FormBand? FormBand { get; init; }

    /// <summary>Контекст буквы в слове (для букв).</summary>
    public LetterContext? LetterContext { get; init; }

    /// <summary>Левый сосед буквы.</summary>
    public string? PreviousLetter { get; init; }

    /// <summary>Правый сосед буквы.</summary>
    public string? NextLetter { get; init; }
}

/// <summary>
/// Минимальный вход сборщика фактов от оценщика. <b>Временная запись до T0.9b</b> (фасад оценщика и <c>EvaluationSummary</c>):
/// <c>Learner</c> на оценщик не ссылается, поэтому берёт только то, что нужно документам (ARCHITECTURE.md §4.1, §4.3; М §8.1, §8.3).
/// </summary>
public sealed record AttemptEvaluationInput
{
    /// <summary>Локальная дата попытки (<c>attempts.local_date</c>); часов в домене нет, дату даёт вызывающий.</summary>
    public required DateOnly LocalDate { get; init; }

    /// <summary>Оценщик распознал попытку (<c>false</c> — решение <c>U0</c>: попытка «не применимо», §4.1).</summary>
    public bool Recognized { get; init; } = true;

    /// <summary>Уверенность оценки; <see cref="Confidence.Low"/> — оси «не применимо», статус не меняется (§4.1).</summary>
    public Confidence Confidence { get; init; } = Confidence.High;

    /// <summary>
    /// Вид явной карточки задания: называет вызывающий (сценарий знает, какую карточку упражнение зачитывает). Бывает и не головной
    /// (E09, E38); сборщик её не подменяет. <see cref="CardKind.RecallMeaningWord"/> (E39) требует <see cref="CorrectGraphemeShare"/> либо «Не помню».
    /// </summary>
    public required CardKind Card { get; init; }

    /// <summary>Результат по цели задания — по ней строится факт явной карточки.</summary>
    public required ElementEvaluation Target { get; init; }

    /// <summary>
    /// Составляющие слова для неявного зачисления: буквы на позициях, ожидаемые соединения, диграфы (§4.3). Пусто, если цель — не слово.
    /// </summary>
    public ImmutableArray<ElementEvaluation> Components { get; init; } = [];

    /// <summary>Латентность до первого штриха, мс (только для цели).</summary>
    public int? LatencyMs { get; init; }

    /// <summary>Длительность, мс.</summary>
    public int? DurationMs { get; init; }

    /// <summary>Использована подсказка (или «Покажи ещё раз», М §8.3).</summary>
    public bool HintUsed { get; init; }

    /// <summary>
    /// Доля верных графем целевого слова, 0..1 (М §14.4). Обязательна для карточки <see cref="CardKind.RecallMeaningWord"/> без «Не помню»:
    /// по ней строится исход значения (порог — <c>learner.vocab.correctGraphemeShare</c>). Для остальных карточек не читается.
    /// Графемой шлюз считает букву слова; верна та, у которой нет находок оси выбора.
    /// </summary>
    public double? CorrectGraphemeShare { get; init; }

    /// <summary>«Не помню» (<c>InkCompletion.GiveUp</c>, E39).</summary>
    public bool GaveUp { get; init; }

    /// <summary>
    /// Задание на бумаге (E27, E34, E35): коробок не меняет, данные для H7 (М §8.1). Признак — здесь, а не в
    /// <see cref="AttemptContext"/>: контракт T0.9a меняет только оркестратор.
    /// </summary>
    public bool OnPaper { get; init; }
}
