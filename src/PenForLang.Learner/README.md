# PenForLang.Learner — заготовка T0.9a

> **Статус контрактов: v1-draft (черновик).** Это не заморозка: до задачи T0.9b (`Evaluation.Abstractions`, фасад оценщика) состав типов и полей может меняться. Записи с `required init`-свойствами выбраны, чтобы новое поле не ломало вызовы.

Нейтральные `AttemptContext`, `AttemptFacts`, `CardKind` (13 видов §3.5, строка хранения — `CardKinds`). Leitner, `KnowledgeUpdater`, `AttemptFactsBuilder` — T1.18, T1.19. На оценщик пока не ссылается (T0.9b).
