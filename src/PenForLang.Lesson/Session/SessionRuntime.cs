using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Session;

/// <summary>
/// Рантайм занятия (минимум T1.32): выдаёт задания плана по одному и перестраивает очередь по результатам.
/// Повторы: просьба сценария <see cref="Requeue"/>, окно карточки Leitner, либо общее правило «последняя оценённая попытка
/// содержит неверный факт» (окно — <c>leitner.box0.requeueAfterTasks</c>, для слов <c>vocab.requeueAfterTasks</c>).
/// Не больше <see cref="SessionPlanConfig.MaxRequeuesPerItem"/> повторов одного элемента. <see cref="RetryNowOnce"/> — один повтор
/// сразу, один раз на исходное задание. Прерванное задание один раз возвращается в голову очереди без смены Id.
/// Детерминирован при одинаковом <see cref="IRandomSource"/>. Не потокобезопасен.
/// </summary>
public sealed class SessionRuntime
{
    private readonly SessionPlanConfig _config;
    private readonly IRandomSource _random;
    private readonly List<TaskSpec> _pending;
    private readonly Dictionary<long, TaskSpec> _issued = [];
    private readonly Dictionary<long, long> _rootOf = [];
    private readonly HashSet<long> _retried = [];
    private readonly HashSet<long> _interrupted = [];
    private readonly Dictionary<string, int> _requeues = new(StringComparer.Ordinal);
    private long _nextId;

    /// <summary>Создаёт рантайм по плану.</summary>
    public SessionRuntime(SessionPlan plan, SessionPlanConfig config, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(random);
        _config = config;
        _random = random;
        _pending = [.. plan.Tasks];
        _nextId = plan.Tasks.Count == 0 ? 1 : plan.Tasks.Max(t => t.Id.Value) + 1;
    }

    /// <summary>Сколько заданий выдано (повторы считаются отдельно).</summary>
    public int IssuedCount { get; private set; }

    /// <summary>Сколько заданий ещё в очереди.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>Очередь пуста.</summary>
    public bool IsFinished => _pending.Count == 0;

    /// <summary>Следующее задание или <c>null</c>, если очередь пуста.</summary>
    public TaskSpec? Next()
    {
        if (_pending.Count == 0)
        {
            return null;
        }

        TaskSpec spec = _pending[0];
        _pending.RemoveAt(0);
        _issued[spec.Id.Value] = spec;
        IssuedCount++;
        return spec;
    }

    /// <summary>Принимает результат выданного задания и при необходимости ставит повтор.</summary>
    /// <param name="result">Результат упражнения.</param>
    /// <param name="cardRequeue">Окно повтора от карточки Leitner (<see cref="CardTransition.Requeue"/>); <c>null</c> — нет.</param>
    /// <exception cref="InvalidOperationException">Задание не выдавалось.</exception>
    public void Report(ExerciseResult result, RequeueWindow? cardRequeue)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!_issued.TryGetValue(result.Task.Value, out TaskSpec? spec))
        {
            throw new InvalidOperationException($"Task {result.Task} was not issued.");
        }

        if (result.End == ExerciseEndReason.Interrupted)
        {
            if (_interrupted.Add(result.Task.Value))
            {
                _pending.Insert(0, spec);
                IssuedCount--;
            }

            return;
        }

        long root = _rootOf.GetValueOrDefault(spec.Id.Value, spec.Id.Value);
        if (result.FollowUps.OfType<RetryNowOnce>().Any() && _retried.Add(root))
        {
            TaskSpec retry = Copy(spec, TaskOrigin.RetryU0, root);
            _pending.Insert(0, retry);
            return;
        }

        RequeueWindow? window = result.FollowUps.OfType<Requeue>().Select(r => (RequeueWindow?)new RequeueWindow(r.MinTasks, r.MaxTasks)).FirstOrDefault()
            ?? cardRequeue
            ?? (HasWrongFact(result) ? (spec.Target.Kind == ItemKind.Word ? _config.WordRequeue : _config.LetterRequeue) : null);
        if (window is not { } w)
        {
            return;
        }

        string key = $"{spec.Target.Kind}:{spec.Target.Value}";
        if (_requeues.GetValueOrDefault(key) >= _config.MaxRequeuesPerItem)
        {
            return;
        }

        _requeues[key] = _requeues.GetValueOrDefault(key) + 1;
        int gap = w.MinTasks + _random.NextInt32(Math.Max(1, w.MaxTasks - w.MinTasks + 1));
        TaskSpec again = Copy(spec, TaskOrigin.Requeue, root);
        _pending.Insert(Math.Min(gap, _pending.Count), again);
    }

    private static bool HasWrongFact(ExerciseResult result)
    {
        AttemptRecord? last = result.Attempts.LastOrDefault(a => a.Facts.Count > 0);
        return last is not null && last.Facts.Any(f => f.Outcome == AttemptOutcome.Wrong);
    }

    private TaskSpec Copy(TaskSpec spec, TaskOrigin origin, long root)
    {
        ulong seed = ((ulong)_random.NextUInt32() << 32) | _random.NextUInt32();
        var id = new TaskId(_nextId++);
        _rootOf[id.Value] = root;
        return spec with
        {
            Id = id,
            Origin = origin,
            Seed = seed,
            Scenario = spec.Scenario == ScenarioMode.FirstEncounter ? ScenarioMode.Adaptive : spec.Scenario,
        };
    }
}
