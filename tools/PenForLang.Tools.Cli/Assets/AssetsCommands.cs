using System.CommandLine;
using System.Text;
using PenForLang.Core.Config;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Команды <c>pfl assets import</c> и <c>pfl assets status</c>: картинки и озвучка от владельца проекта (релиз 0.0.1).</summary>
public static class AssetsCommands
{
    /// <summary>Код завершения: всё хорошо.</summary>
    public const int ExitOk = 0;

    /// <summary>Код завершения: были ошибки в файлах или минимум не набран.</summary>
    public const int ExitFailed = 1;

    /// <summary>Код завершения: неверный вызов (нет папки контента, пакета, конфигурации).</summary>
    public const int ExitUsage = 2;

    /// <summary>Команда-группа <c>assets</c> с подкомандами.</summary>
    public static Command CreateAssetsCommand()
    {
        var content = new Option<string?>("--content") { Description = "Корень контента (по умолчанию content, найденный вверх от текущего каталога)." };
        var pack = new Option<string?>("--pack") { Description = "Идентификатор пакета (по умолчанию единственный пакет в content/packs)." };

        var inbox = new Option<string?>("--inbox") { Description = "Папка приёма (по умолчанию <content>/inbox)." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Только проверить и показать, что будет сделано; ничего не записывать." };
        var import = new Command("import", "Импорт картинок и звука из папки приёма в контент: проверка файлов, копирование, манифесты.");
        import.Options.Add(inbox);
        import.Options.Add(content);
        import.Options.Add(pack);
        import.Options.Add(dryRun);
        import.SetAction(r => Import(
            r.GetValue(content), r.GetValue(pack), r.GetValue(inbox), r.GetValue(dryRun), DateOnly.FromDateTime(DateTime.Now),
            r.InvocationConfiguration.Output, r.InvocationConfiguration.Error));

        var require = new Option<bool>("--require-minimum") { Description = "Вернуть ненулевой код, пока минимум релиза 0.0.1 не набран." };
        var status = new Command("status", "Что уже есть из картинок и звука и чего не хватает.");
        status.Options.Add(content);
        status.Options.Add(pack);
        status.Options.Add(require);
        status.SetAction(r => Status(r.GetValue(content), r.GetValue(pack), r.GetValue(require), r.InvocationConfiguration.Output, r.InvocationConfiguration.Error));

        var assets = new Command("assets", "Картинки и озвучка от владельца проекта: импорт из папки приёма и отчёт о наличии.");
        assets.Subcommands.Add(import);
        assets.Subcommands.Add(status);
        return assets;
    }

    /// <summary><c>pfl assets import</c>.</summary>
    public static int Import(string? contentRoot, string? packId, string? inboxPath, bool dryRun, DateOnly today, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (!Prepare(contentRoot, packId, error, out string root, out AssetPack? pack, out AssetsConfig? config))
        {
            return ExitUsage;
        }

        string inbox = Path.GetFullPath(inboxPath ?? Path.Combine(root, "inbox"));
        if (!Directory.Exists(inbox))
        {
            error.WriteLine($"Папки приёма «{inbox}» нет: положите туда файлы (см. README рядом).");
            return ExitUsage;
        }

        AssetImportReport report = AssetImporter.Run(pack!, config!, inbox, dryRun, today);
        if (dryRun)
        {
            output.WriteLine("Пробный запуск (--dry-run): ничего не записано.");
        }

        foreach (string line in report.Log)
        {
            output.WriteLine(line);
        }

        foreach (AssetDiagnostic d in report.Diagnostics.OrderBy(d => d.File, StringComparer.Ordinal))
        {
            (d.Severity == AssetSeverity.Error ? error : output).WriteLine($"{(d.Severity == AssetSeverity.Error ? "ОШИБКА" : "предупреждение")}: {d.File} — {d.Message}");
        }

        output.WriteLine();
        output.WriteLine(FormattableString.Invariant(
            $"Итог: импортировано {report.New + report.Replaced} (новых {report.New}, заменено {report.Replaced}), без изменений {report.Unchanged}, с ошибками {report.Errors}, предупреждений {report.Warnings}."));
        AssetStatusReport.Build(pack!, config!, _ => true).Write(output, withTables: false);
        return report.Errors > 0 ? ExitFailed : ExitOk;
    }

    /// <summary><c>pfl assets status</c>.</summary>
    public static int Status(string? contentRoot, string? packId, bool requireMinimum, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (!Prepare(contentRoot, packId, error, out string root, out AssetPack? pack, out AssetsConfig? config))
        {
            return ExitUsage;
        }

        AssetStatusReport report = AssetStatusReport.Build(pack!, config!, path => File.Exists(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar))));
        report.Write(output);
        return requireMinimum && !report.MinimumMet ? ExitFailed : ExitOk;
    }

    private static bool Prepare(string? contentRoot, string? packId, TextWriter error, out string root, out AssetPack? pack, out AssetsConfig? config)
    {
        pack = null;
        config = null;
        string? found = contentRoot ?? StyleCommands.FindContentRoot() ?? "content";
        root = Path.GetFullPath(found);
        if (!Directory.Exists(root))
        {
            error.WriteLine($"Папки контента «{root}» нет (укажите --content).");
            return false;
        }

        try
        {
            config = AssetsConfig.Load(root);
            pack = AssetPack.Load(root, packId);
            return true;
        }
        catch (ConfigException ex)
        {
            error.WriteLine("Конфигурация content/config неверна: " + string.Join("; ", ex.Issues));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            error.WriteLine(ex.Message);
        }

        return false;
    }
}
