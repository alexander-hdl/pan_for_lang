using PenForLang.Curriculum.Pack;

namespace PenForLang.Tools.Cli;

/// <summary>
/// Проверка контент-пакета для <c>pfl validate &lt;pack-dir&gt;</c> (T1.12). Отдельной команды нет: <see cref="StyleCommands.Validate"/>
/// передаёт сюда каталог, в котором лежит <c>pack.json</c>.
/// </summary>
public static class PackCommands
{
    /// <summary>Имя каталога-родителя пакетов внутри корня контента.</summary>
    public const string PacksDirectoryName = "packs";

    /// <summary>Каталог похож на контент-пакет (в нём есть <c>pack.json</c>).</summary>
    public static bool IsPackDirectory(string directory) => File.Exists(Path.Combine(directory, PackLoader.ManifestFile));

    /// <summary>
    /// Проверяет пакет. Корень контента — каталог на два уровня выше (<c>&lt;root&gt;/packs/&lt;id&gt;</c>): в нём лежат
    /// <c>audio/manifest.json</c> и <c>media/</c>.
    /// </summary>
    /// <param name="packDirectory">Каталог пакета.</param>
    /// <param name="output">Стандартный вывод.</param>
    /// <param name="error">Вывод ошибок.</param>
    /// <param name="skipAudioFiles">Не сверять файлы звука с манифестом (по умолчанию сверяются, если в корне контента есть <c>audio/clips</c>).</param>
    public static int Validate(string packDirectory, TextWriter output, TextWriter error, bool skipAudioFiles = false)
    {
        var pack = new DirectoryInfo(Path.GetFullPath(packDirectory));
        if (pack.Parent is not { Name: PacksDirectoryName, Parent: { } root })
        {
            error.WriteLine($"error: '{packDirectory}' must be <content-root>/{PacksDirectoryName}/<pack-id> so that audio/ and media/ are found next to {PacksDirectoryName}/.");
            return StyleCommands.ExitUsage;
        }

        var source = new DirectoryContentSource(root.FullName);
        var options = new PackLoadOptions { VerifyAudioFiles = !skipAudioFiles && Directory.Exists(Path.Combine(root.FullName, "audio", "clips")) };
        PackLoadResult result = PackLoader.Load(source, PacksDirectoryName + "/" + pack.Name, options);
        foreach (PackIssue warning in result.Warnings)
        {
            output.WriteLine($"warning: {warning}");
        }

        if (result.Pack is not { } loaded)
        {
            foreach (PackIssue issue in result.Errors)
            {
                error.WriteLine($"error: {issue}");
            }

            error.WriteLine($"FAILED: {result.Errors.Count()} error(s) in {packDirectory}");
            return StyleCommands.ExitInvalid;
        }

        output.WriteLine($"OK: pack '{loaded.Manifest.Id}' {loaded.Manifest.Version}: {loaded.Blocks.Blocks.Length} block(s), {loaded.Words.Count()} word(s), {result.Warnings.Count()} warning(s).");
        return StyleCommands.ExitOk;
    }
}
