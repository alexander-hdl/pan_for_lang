using PenForLang.Core;

namespace PenForLang.Tools.Cli;

/// <summary>
/// Источник контента поверх каталога файловой системы. Живёт в инструменте (не в доменных сборках: R2) —
/// в продукте эту роль будет играть <c>FileContentSource</c> из <c>Infrastructure</c>.
/// Пути проходят <see cref="ContentPath.Validate"/>, поэтому выйти за корень нельзя.
/// </summary>
public sealed class DirectoryContentSource : IContentSource
{
    private readonly string _root;

    /// <summary>Создаёт источник.</summary>
    /// <param name="rootDirectory">Корневой каталог (должен существовать).</param>
    /// <exception cref="DirectoryNotFoundException">Каталога нет.</exception>
    public DirectoryContentSource(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootDirectory);
        _root = Path.GetFullPath(rootDirectory);
        if (!Directory.Exists(_root))
        {
            throw new DirectoryNotFoundException($"Content directory '{_root}' does not exist.");
        }
    }

    /// <summary>Корневой каталог (абсолютный путь).</summary>
    public string Root => _root;

    /// <inheritdoc />
    public bool Exists(string relativePath)
    {
        ContentPath.Validate(relativePath);
        return ExistsExactCase(relativePath);
    }

    /// <inheritdoc />
    public Stream Open(string relativePath)
    {
        ContentPath.Validate(relativePath);
        string full = Resolve(relativePath);
        if (!ExistsExactCase(relativePath))
        {
            throw new FileNotFoundException($"Content '{relativePath}' not found.", relativePath);
        }

        return new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> List(string relativeDirectory)
    {
        ContentPath.Validate(relativeDirectory, allowEmpty: true);
        string directory = relativeDirectory.Length == 0 ? _root : Resolve(relativeDirectory);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(_root, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Файл есть и каждый сегмент пути совпадает по регистру (контракт <see cref="IContentSource"/> различает регистр;
    /// на Windows и macOS файловая система — нет, поэтому имена сверяются перечислением каталога).
    /// </summary>
    private bool ExistsExactCase(string relativePath)
    {
        string current = _root;
        string[] segments = relativePath.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            bool last = i == segments.Length - 1;
            string? match = (last
                ? Directory.EnumerateFiles(current)
                : Directory.EnumerateDirectories(current))
                .FirstOrDefault(entry => string.Equals(Path.GetFileName(entry), segments[i], StringComparison.Ordinal));
            if (match is null)
            {
                return false;
            }

            current = match;
        }

        return true;
    }

    private string Resolve(string relativePath) => Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
