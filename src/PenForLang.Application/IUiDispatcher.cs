namespace PenForLang.Application;

/// <summary>
/// Абстракция диспетчера UI (ARCHITECTURE.md §2.5, §7.10): результат фоновой работы возвращается в UI-поток через этот порт,
/// ViewModel тестируются без окна.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>Выполняется ли вызывающий код уже в потоке UI.</summary>
    bool CheckAccess();

    /// <summary>Ставит действие в очередь UI-потока и не ждёт его выполнения.</summary>
    void Post(Action action);

    /// <summary>Выполняет действие в потоке UI и завершается, когда оно выполнено.</summary>
    Task InvokeAsync(Action action, CancellationToken ct);
}
