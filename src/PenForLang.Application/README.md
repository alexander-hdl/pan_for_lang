# PenForLang.Application — заготовка T0.9a

Здесь только порты: `IAudioService`, `IPdfRenderer`, `IUiDispatcher` (ARCHITECTURE.md §2.2, §8.1).
Порты хранения `I*Repository` (профили, попытки, `item_state`, `card_state`…) архитектура по именам не перечисляет;
их объявит T1.35 вместе со схемой БД. `IContentSource` объявлен в `Core` (V0.3) и здесь не дублируется.
