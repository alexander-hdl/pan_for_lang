namespace PenForLang.Core;

/// <summary>
/// Уверенность оценки (ARCHITECTURE.md §6.2: <c>Confidence { High, Medium, Low }</c>; колонка <c>attempts.confidence</c>, §3.5).
/// При <see cref="Low"/> негативной обратной связи нет, а <c>Learner</c> по такой попытке статус не повышает (§4.1).
/// </summary>
/// <remarks>
/// TODO(T0.9a): в <c>Evaluation</c> (V0) и в InkLab есть одноимённые перечисления. Когда <c>Evaluation.Abstractions</c> появится (T0.9b),
/// оценщик должен перейти на этот тип; до тех пор файлы, подключающие и <c>PenForLang.Core</c>, и <c>PenForLang.Evaluation</c>, пишут тип полностью.
/// </remarks>
public enum Confidence
{
    /// <summary>Высокая.</summary>
    High,

    /// <summary>Средняя.</summary>
    Medium,

    /// <summary>Низкая.</summary>
    Low,
}
