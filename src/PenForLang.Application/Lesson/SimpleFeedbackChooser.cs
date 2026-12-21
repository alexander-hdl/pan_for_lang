using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Application.Lesson;

/// <summary>
/// Минимальный выбор обратной связи (полный <c>FeedbackPlanner</c> — вне этого шага): одна подсказка по самой важной находке
/// (меньший <see cref="EvaluatedFinding.Priority"/> — важнее; при равенстве — первая). Подсветки, частоты и смены способа нет.
/// </summary>
/// <remarks>
/// Правила: <see cref="FeedbackPolicyKind.None"/> и <see cref="FeedbackPolicyKind.SummaryAfterSeries"/> — без плана (сводку по серии строит
/// другой слой); <see cref="FeedbackPolicyKind.StopOnly"/> — подсказка только по стоп-ошибке; не распознано или <see cref="Confidence.Low"/> —
/// только нейтральная фраза без подсказки (§4.1, принцип 6); верная попытка — похвала; <see cref="FeedbackPolicyKind.RevealAnswer"/> после
/// ошибки показывает слово и его звук.
/// </remarks>
public static class SimpleFeedbackChooser
{
    /// <summary>Выбирает обратную связь; <c>null</c> — показывать нечего.</summary>
    /// <param name="policy">Политика задания.</param>
    /// <param name="recognized">Оценщик распознал попытку.</param>
    /// <param name="confidence">Уверенность оценки.</param>
    /// <param name="facts">Факты попытки (исход определяет «верно/неверно»).</param>
    /// <param name="findings">Находки оценщика.</param>
    public static FeedbackPlan? Choose(
        FeedbackPolicyKind policy, bool recognized, Confidence confidence, IReadOnlyList<AttemptFacts> facts, IReadOnlyList<EvaluatedFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(findings);
        if (policy is FeedbackPolicyKind.None or FeedbackPolicyKind.SummaryAfterSeries)
        {
            return null;
        }

        if (!recognized || confidence == Confidence.Low)
        {
            return Plan(policy, null, FeedbackKeys.Neutral, null);
        }

        bool wrong = facts.Any(f => f.Outcome == AttemptOutcome.Wrong);
        if (!wrong)
        {
            return Plan(policy, null, FeedbackKeys.Praise, null);
        }

        if (policy == FeedbackPolicyKind.RevealAnswer)
        {
            return Plan(policy, null, null, new RevealAnswerPlan(ShowWord: true, PlaySound: true, ShowPicture: false, ShowTranslation: false));
        }

        EvaluatedFinding? best = null;
        foreach (EvaluatedFinding f in findings)
        {
            if (f.PhraseKey is null || (policy == FeedbackPolicyKind.StopOnly && !f.IsStop))
            {
                continue;
            }

            if (best is null || f.Priority < best.Priority)
            {
                best = f;
            }
        }

        return Plan(policy, best is null ? null : new FeedbackHint(best.PhraseKey!, best.Code), null, null);
    }

    private static FeedbackPlan Plan(FeedbackPolicyKind policy, FeedbackHint? hint, string? praise, RevealAnswerPlan? reveal) =>
        new(policy, hint, [], praise, reveal, ImmutableArray<FollowUpAction>.Empty);
}
