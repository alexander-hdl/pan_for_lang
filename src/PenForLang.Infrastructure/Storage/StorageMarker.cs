namespace PenForLang.Infrastructure.Storage;

/// <summary>
/// Публичная точка привязки сборки: остальные типы хранилища internal, а архитектурным тестам (R1) нужен тип сборки.
/// Подключение хранилища к приложению — следующий этап (порты уйдут в Application).
/// </summary>
public static class StorageMarker
{
    /// <summary>Версия схемы, до которой доводят базу встроенные миграции.</summary>
    public static int LatestSchemaVersion => MigrationScript.Embedded()[^1].Version;
}
