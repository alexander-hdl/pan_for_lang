using System.Collections.Immutable;

namespace PenForLang.Lesson.Exercises;

/// <summary>Ошибка реестра сценариев: неизвестный код, дубликат, цель не поддержана.</summary>
public sealed class ScenarioRegistryException : Exception
{
    /// <summary>Создаёт исключение.</summary>
    public ScenarioRegistryException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Реестр сценариев по коду упражнения (ARCHITECTURE.md §5.1, §5.5). Строится один раз из всех сценариев;
/// дубликат кода и пустой код отвергаются при создании, неизвестный код — при выборе.
/// </summary>
public sealed class ScenarioRegistry
{
    private readonly ImmutableSortedDictionary<string, IExerciseScenario> _byCode;

    /// <summary>Создаёт реестр.</summary>
    /// <exception cref="ScenarioRegistryException">Пустой код или два сценария с одним кодом.</exception>
    public ScenarioRegistry(IEnumerable<IExerciseScenario> scenarios)
    {
        ArgumentNullException.ThrowIfNull(scenarios);
        ImmutableSortedDictionary<string, IExerciseScenario>.Builder builder =
            ImmutableSortedDictionary.CreateBuilder<string, IExerciseScenario>(StringComparer.Ordinal);
        foreach (IExerciseScenario scenario in scenarios)
        {
            if (string.IsNullOrWhiteSpace(scenario.Code))
            {
                throw new ScenarioRegistryException($"Scenario {scenario.GetType().Name} has an empty exercise code.");
            }

            if (!builder.TryAdd(scenario.Code, scenario))
            {
                throw new ScenarioRegistryException(
                    $"Exercise code '{scenario.Code}' is registered twice ({builder[scenario.Code].GetType().Name} and {scenario.GetType().Name}).");
            }
        }

        _byCode = builder.ToImmutable();
    }

    /// <summary>Зарегистрированные коды по возрастанию.</summary>
    public IReadOnlyCollection<string> Codes => [.. _byCode.Keys];

    /// <summary>Сценарий по коду.</summary>
    /// <exception cref="ScenarioRegistryException">Кода нет в реестре.</exception>
    public IExerciseScenario Get(string exerciseCode)
    {
        ArgumentNullException.ThrowIfNull(exerciseCode);
        return _byCode.TryGetValue(exerciseCode, out IExerciseScenario? scenario)
            ? scenario
            : throw new ScenarioRegistryException($"No scenario is registered for exercise code '{exerciseCode}'.");
    }

    /// <summary>Пробует найти сценарий по коду.</summary>
    public bool TryGet(string exerciseCode, out IExerciseScenario? scenario) =>
        _byCode.TryGetValue(exerciseCode, out scenario);

    /// <summary>Сценарий для задания; проверяет, что вид цели сценарием поддержан.</summary>
    /// <exception cref="ScenarioRegistryException">Кода нет или цель не того вида.</exception>
    public IExerciseScenario Resolve(TaskSpec task)
    {
        ArgumentNullException.ThrowIfNull(task);
        IExerciseScenario scenario = Get(task.ExerciseCode);
        return scenario.Targets.Contains(task.Target.Kind)
            ? scenario
            : throw new ScenarioRegistryException(
                $"Exercise '{task.ExerciseCode}' does not support target kind {task.Target.Kind}.");
    }

    /// <summary>Коды каталога, для которых сценария нет (для <c>pfl validate</c>, ARCHITECTURE.md §5.5).</summary>
    public IReadOnlyList<string> MissingFrom(IEnumerable<string> catalogCodes)
    {
        ArgumentNullException.ThrowIfNull(catalogCodes);
        return [.. catalogCodes.Where(code => !_byCode.ContainsKey(code)).Order(StringComparer.Ordinal)];
    }
}
