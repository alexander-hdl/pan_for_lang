# PenForLang.Infrastructure — заготовка T0.9a

> **Статус контрактов: v1-draft (черновик).** Это не заморозка: до задачи T0.9b (`Evaluation.Abstractions`, фасад оценщика) состав типов и полей может меняться. Записи с `required init`-свойствами выбраны, чтобы новое поле не ломало вызовы.

Пока пустая сборка: `SqliteDb`, `MigrationRunner`, `*Repository`, `FileContentSource`, `PdfWorksheetRenderer` — задачи T1.x.
Единственная продуктовая сборка, которой R1 разрешает Sqlite и PDFsharp; пакеты добавит та задача, которой они понадобятся
(через `Directory.Packages.props`, с лицензией).
