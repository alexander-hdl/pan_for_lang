using System.Collections.Immutable;
using PenForLang.Ink;

namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>Общие мелочи сценариев блока 1: разбор исхода попытки и сборка составных стимулов (внутреннее).</summary>
internal static class ScenarioKit
{
    /// <summary>Письмо было, но оценки нет (<c>U0</c>: не распознано) — «Не помню» и прерывание сюда не относятся.</summary>
    public static bool Unrecognized(AttemptRecord a) =>
        a.Completion is not (null or InkCompletion.Cancelled or InkCompletion.GiveUp) && a.Facts.Count == 0;

    /// <summary>Есть факт с ошибочным исходом.</summary>
    public static bool HasWrong(AttemptRecord a) => a.Facts.Any(f => f.Outcome == Learner.AttemptOutcome.Wrong);

    /// <summary>Просьба «повторить сразу один раз» при <c>U0</c>; из самого повтора (<see cref="TaskOrigin.RetryU0"/>) её не просят.</summary>
    public static IEnumerable<FollowUpAction> RetryIfUnrecognized(TaskSpec task, IReadOnlyList<AttemptRecord> attempts)
    {
        if (task.Origin != TaskOrigin.RetryU0 && attempts.Count > 0 && Unrecognized(attempts[^1]))
        {
            yield return new RetryNowOnce();
        }
    }

    public static StimulusSet Set(params StimulusSpec[] parts) => new([.. parts]);

    public static ImmutableArray<Core.AudioKey> Keys(params Core.AudioKey[] keys) => [.. keys];
}
