using System.Collections.Immutable;
using System.Text.Json;
using PenForLang.Core;

namespace PenForLang.Curriculum.Pack;

/// <summary>
/// Загрузчик контент-пакета (ARCHITECTURE.md §3.3) через <see cref="IContentSource"/>: читает файлы строго по модели,
/// затем запускает семантические правила <see cref="PackValidator"/>. Пакет с ошибками не возвращается.
/// </summary>
public static class PackLoader
{
    /// <summary>Имя манифеста внутри каталога пакета.</summary>
    public const string ManifestFile = "pack.json";

    /// <summary>Предел размера одного JSON-файла (§11.6: лимиты при разборе).</summary>
    public const int MaxFileBytes = 16 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = false,
    };

    /// <summary>Загружает и проверяет пакет.</summary>
    /// <param name="source">Источник контента с корнем контента (<c>packs/</c>, <c>audio/</c>, <c>media/</c> лежат в нём).</param>
    /// <param name="packDirectory">Каталог пакета относительно корня (<c>packs/core-en-ru</c>).</param>
    /// <param name="options">Параметры; <c>null</c> — по умолчанию.</param>
    public static PackLoadResult Load(IContentSource source, string packDirectory, PackLoadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ContentPath.Validate(packDirectory);
        options ??= new PackLoadOptions();
        var issues = new IssueList();
        string prefix = packDirectory + "/";

        PackManifest? manifest = Read<PackManifest>(source, prefix + ManifestFile, PackSchemas.Pack, issues, m => m.Schema, required: true);
        if (manifest is null)
        {
            return new PackLoadResult(null, issues.ToImmutable());
        }

        ImmutableArray<string> listed = ResolveFiles(source, prefix, manifest, issues);
        BlocksFile? blocks = ReadListed<BlocksFile>(source, prefix, listed, "blocks.json", PackSchemas.Blocks, b => b.Schema, true, issues);
        TrapsFile? traps = ReadListed<TrapsFile>(source, prefix, listed, "traps.json", PackSchemas.Traps, t => t.Schema, true, issues);
        MediaFile? media = ReadListed<MediaFile>(source, prefix, listed, "media.json", PackSchemas.Media, m => m.Schema, true, issues);
        SoundCardsFile? cards = ReadListed<SoundCardsFile>(source, prefix, listed, "sound-cards.json", PackSchemas.SoundCards, c => c.Schema, false, issues);
        ExerciseCatalogFile? exercises = ReadListed<ExerciseCatalogFile>(source, prefix, listed, "exercises.json", PackSchemas.Exercises, c => c.Schema, false, issues);

        var wordFiles = ImmutableArray.CreateBuilder<LoadedWords>();
        foreach (string path in listed.Where(p => p.StartsWith("words/", StringComparison.Ordinal) && p.EndsWith(".json", StringComparison.Ordinal)))
        {
            if (Read<WordsFile>(source, prefix + path, PackSchemas.Words, issues, w => w.Schema, required: true) is { } words)
            {
                wordFiles.Add(new LoadedWords(prefix + path, words));
            }
        }

        if (wordFiles.Count == 0 && !issues.HasErrors)
        {
            issues.Error(prefix + ManifestFile, "files", "pack.words.none", "the pack lists no word files (words/*.json)");
        }

        AudioManifest? audio = null;
        if (source.Exists(options.AudioManifestPath))
        {
            audio = Read<AudioManifest>(source, options.AudioManifestPath, PackSchemas.AudioManifest, issues, a => a.Schema, required: true);
        }
        else
        {
            issues.Error(options.AudioManifestPath, string.Empty, "audio.manifest.missing", $"audio manifest '{options.AudioManifestPath}' does not exist");
        }

        if (issues.HasErrors || blocks is null || traps is null || media is null)
        {
            return new PackLoadResult(null, issues.ToImmutable());
        }

        var pack = new ContentPack
        {
            Directory = packDirectory,
            Manifest = manifest,
            Blocks = blocks,
            WordFiles = wordFiles.ToImmutable(),
            Traps = traps,
            SoundCards = cards ?? new SoundCardsFile { Schema = PackSchemas.SoundCards, Cards = [] },
            Media = media,
            Audio = audio,
            Exercises = exercises,
        };

        PackValidator.Validate(source, pack, options, issues);
        return new PackLoadResult(issues.HasErrors ? null : pack, issues.ToImmutable());
    }

    private static T? ReadListed<T>(
        IContentSource source, string prefix, ImmutableArray<string> listed, string name, string schema,
        Func<T, string> schemaOf, bool required, IssueList issues)
        where T : class
    {
        if (!listed.Contains(name, StringComparer.Ordinal))
        {
            if (required)
            {
                issues.Error(prefix + ManifestFile, "files", "pack.file.notListed", $"required file '{name}' is not listed in 'files'");
            }
            else if (name == "exercises.json")
            {
                issues.Warning(prefix + ManifestFile, "files", "exercises.catalog.absent", "exercise code catalog 'exercises.json' is not listed; the E-code check is skipped");
            }

            return null;
        }

        return Read(source, prefix + name, schema, issues, schemaOf, required: true);
    }

    private static ImmutableArray<string> ResolveFiles(IContentSource source, string prefix, PackManifest manifest, IssueList issues)
    {
        var result = new SortedSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < manifest.Files.Length; i++)
        {
            string pattern = manifest.Files[i];
            string where = $"files[{i}]";
            if (!IsSafeRelative(pattern))
            {
                issues.Error(prefix + ManifestFile, where, "pack.file.path", $"'{pattern}' is not a valid relative path");
                continue;
            }

            int star = pattern.IndexOf('*', StringComparison.Ordinal);
            if (star < 0)
            {
                if (source.Exists(prefix + pattern))
                {
                    result.Add(pattern);
                }
                else
                {
                    issues.Error(prefix + ManifestFile, where, "pack.file.missing", $"listed file '{pattern}' does not exist");
                }

                continue;
            }

            int slash = pattern.LastIndexOf('/');
            if (star < slash + 1 || pattern.IndexOf('*', star + 1) >= 0)
            {
                issues.Error(prefix + ManifestFile, where, "pack.file.path", $"'{pattern}': a wildcard is allowed only once, in the last path segment");
                continue;
            }

            string directory = slash < 0 ? string.Empty : pattern[..slash];
            string namePattern = pattern[(slash + 1)..];
            string[] parts = namePattern.Split('*');
            int before = result.Count;
            foreach (string file in source.List(prefix + directory))
            {
                string relative = file[prefix.Length..];
                int fileSlash = relative.LastIndexOf('/');
                string fileDirectory = fileSlash < 0 ? string.Empty : relative[..fileSlash];
                string name = relative[(fileSlash + 1)..];
                if (fileDirectory == directory && name.Length >= parts[0].Length + parts[1].Length
                    && name.StartsWith(parts[0], StringComparison.Ordinal) && name.EndsWith(parts[1], StringComparison.Ordinal))
                {
                    result.Add(relative);
                }
            }

            if (result.Count == before)
            {
                issues.Error(prefix + ManifestFile, where, "pack.file.missing", $"pattern '{pattern}' matches no file");
            }
        }

        return [.. result];
    }

    private static bool IsSafeRelative(string path)
    {
        try
        {
            ContentPath.Validate(path);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static T? Read<T>(IContentSource source, string path, string schema, IssueList issues, Func<T, string> schemaOf, bool required)
        where T : class
    {
        if (!source.Exists(path))
        {
            if (required)
            {
                issues.Error(path, string.Empty, "file.missing", $"file '{path}' does not exist");
            }

            return null;
        }

        byte[] bytes;
        using (Stream stream = source.Open(path))
        {
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxFileBytes)
                {
                    issues.Error(path, string.Empty, "file.tooLarge", $"file exceeds the limit of {MaxFileBytes} bytes");
                    return null;
                }
            }

            bytes = buffer.ToArray();
        }

        T? value;
        try
        {
            value = JsonSerializer.Deserialize<T>(bytes, JsonOptions);
        }
        catch (JsonException exception)
        {
            issues.Error(path, exception.Path ?? string.Empty, "json.invalid", exception.Message);
            return null;
        }

        if (value is null)
        {
            issues.Error(path, string.Empty, "json.invalid", "the file contains null");
            return null;
        }

        string actual = schemaOf(value);
        if (!string.Equals(actual, schema, StringComparison.Ordinal))
        {
            issues.Error(path, "schema", "schema.mismatch", $"expected schema '{schema}' but found '{actual}'");
            return null;
        }

        return value;
    }
}
