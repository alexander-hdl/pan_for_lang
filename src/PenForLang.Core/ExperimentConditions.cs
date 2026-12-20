using System.Collections.Immutable;

namespace PenForLang.Core;

/// <summary>
/// Условия эксперимента пилота, разрешённые для задания: «список id + переопределения» (ARCHITECTURE.md §3.6, A21).
/// Разрешает <c>ExperimentResolver</c> (T1.17); здесь только контракт данных.
/// </summary>
/// <param name="Ids">Идентификаторы действующих условий (например, H5).</param>
/// <param name="Overrides">Переопределения ключей конфигурации: ключ → значение (в канонической JSON-записи).</param>
public sealed record ExperimentConditions(ImmutableArray<string> Ids, ImmutableDictionary<string, string> Overrides)
{
    /// <summary>Нет действующих условий.</summary>
    public static ExperimentConditions None { get; } =
        new(ImmutableArray<string>.Empty, ImmutableDictionary<string, string>.Empty);
}
