using PenForLang.Lesson.Exercises.Scenarios;

namespace PenForLang.Lesson.Exercises;

/// <summary>Наборы сценариев для <see cref="ScenarioRegistry"/>.</summary>
public static class ScenarioCatalog
{
    /// <summary>Сценарии блока 1: E01, E02, E03, E04, E07, E14, E15, E16, E21, E37, E39.</summary>
    public static IEnumerable<IExerciseScenario> Block1(ExerciseSteps steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        return
        [
            new DemonstrateScenario(steps),
            new TraceScenario(steps),
            new CopyScenario(steps),
            new MemoryWriteScenario(steps),
            new SoundToLetterScenario(steps),
            new ReadWordScenario(steps),
            new ReadWriteScenario(steps),
            new DictationScenario(steps),
            new PhraseCopyScenario(steps),
            new FirstEncounterWordScenario(steps),
            new PictureToWordScenario(steps),
        ];
    }
}
