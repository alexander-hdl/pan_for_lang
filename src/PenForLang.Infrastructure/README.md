# PenForLang.Infrastructure

Единственная продуктовая сборка, которой R1 разрешает Sqlite и PDFsharp (пакеты — через `Directory.Packages.props`).

**R4 — хранение прогресса в SQLite** (`Storage/`, `Migrations/`): файл базы по пути из корня композиции, нумерованные встроенные
миграции с контрольными суммами и копией перед применением, WAL + `foreign_keys=ON` + `synchronous=NORMAL`; числа — `content/config/storage.json`.
Порты (`IProgressDatabase`, `IProgressTransaction`, `I*Repository`) пока `internal`: контракты T1.35 в `Application` не утверждены.
К `App.Wpf` хранилище не подключено. Остальное (`FileContentSource`, PDF, бумага, согласия) — задачи T1.x.
