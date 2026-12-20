# PenForLang.Lesson — заготовка T0.9a

> **Статус контрактов: v1-draft (черновик).** Это не заморозка: до задачи T0.9b (`Evaluation.Abstractions`, фасад оценщика) состав типов и полей может меняться. Записи с `required init`-свойствами выбраны, чтобы новое поле не ломало вызовы.

Пространства `Lesson.Exercises` (примитивы, `IExerciseHost`, `IExerciseScenario`, `TaskSpec`, `CompletionPolicy`) и `Lesson.Feedback` (`FeedbackPlan`). Сценарии, `ScriptedExerciseHost`, планировщик — T1.25, T1.30. `PresentAsync` заменяет всю область стимула; одновременный показ — `StimulusSet`.
