# PenForLang.Learner — заготовка T0.9a

> **Статус контрактов: v1-draft (черновик).** Это не заморозка: до задачи T0.9b (`Evaluation.Abstractions`, фасад оценщика) состав типов и полей может меняться. Записи с `required init`-свойствами выбраны, чтобы новое поле не ломало вызовы.

Нейтральные `AttemptContext`, `AttemptFacts`, `CardKind` (13 видов §3.5, строка хранения — `CardKinds`). `CardState`, `Leitner` (переходы М §8.3), `LeitnerConfig`, `OutcomeClassifier` (две оси, мягкие процессные ошибки) — T1.18. `KnowledgeUpdater`, `AttemptFactsBuilder` — T1.19+. На оценщик пока не ссылается (T0.9b).
