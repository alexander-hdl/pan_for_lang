using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Состояние головной карточки (строка <c>card_state</c>, ARCHITECTURE.md §3.5) без <c>word_pool</c> (его ведут T1.35 и T1.44).
/// Неизменяемая запись: переходы Leitner возвращают новую (<see cref="Leitner.Apply"/>).
/// </summary>
/// <param name="Item">Элемент.</param>
/// <param name="Kind">Вид карточки; обязан быть головным (<see cref="CardKinds.IsHead"/>).</param>
/// <param name="Box">Коробка: 0–6, у <see cref="CardKind.RecallMeaningWord"/> 0–8.</param>
/// <param name="DueOn">Дата следующего показа (<c>due_on</c>); для коробки 0 — дата последнего показа: повтор идёт внутри занятия.</param>
/// <param name="TrapBoostActive">Множитель интервала ловушки ещё действует (М §8.3).</param>
/// <param name="Lapses">Сколько раз карточка возвращалась из-за ошибки.</param>
/// <param name="LastOutcome">Исход последней попытки (<c>last_outcome</c>).</param>
/// <param name="LastAdvancedOn">Дата последнего продвижения (<c>last_advanced_on</c>): по ней T1.19 держит правило «не чаще раза в день».</param>
public sealed record CardState(
    ItemId Item,
    CardKind Kind,
    int Box,
    DateOnly DueOn,
    bool TrapBoostActive,
    int Lapses,
    AttemptOutcome? LastOutcome,
    DateOnly? LastAdvancedOn)
{
    /// <summary>Новая карточка: коробка 0, показ сегодня.</summary>
    /// <exception cref="ArgumentException">Вид карточки не головной.</exception>
    public static CardState New(ItemId item, CardKind kind, DateOnly today, bool trap = false)
    {
        if (!kind.IsHead())
        {
            throw new ArgumentException($"Card kind {kind} is passive: it has no Leitner schedule.", nameof(kind));
        }

        return new CardState(item, kind, 0, today, trap, 0, null, null);
    }

    /// <summary>Карточка готова к повторению на дату <paramref name="date"/> (<c>due_on</c> ≤ дата).</summary>
    public bool IsDue(DateOnly date) => DueOn <= date;
}
