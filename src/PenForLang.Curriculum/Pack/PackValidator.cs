using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using PenForLang.Core;

namespace PenForLang.Curriculum.Pack;

/// <summary>
/// Семантические правила контент-пакета (ARCHITECTURE.md §3.3, §3.3.1, §5.5; задача T1.12). Числовых порогов методики здесь нет:
/// правила структурные (состав, ссылки, полнота).
/// </summary>
public static partial class PackValidator
{
    private const string Vowels = "aeiou";
    private const int MaxImagesPerWord = 3;
    private const int MaxExamplesPerWord = 3;
    private const string MediaPrefix = "media/";

    // Форматы картинок по §3.3.1: после нормализации PNG или JPEG; SVG — в примерах §3.3 (words/…/cat.svg) и для заглушек и рисунков.
    private static readonly string[] MediaExtensions = [".png", ".jpg", ".jpeg", ".svg"];

    /// <summary>Проверяет загруженный пакет и возвращает замечания (для тестов и повторных проверок).</summary>
    /// <param name="source">Источник: нужен для проверки существования и хеша медиафайлов.</param>
    /// <param name="pack">Пакет.</param>
    /// <param name="options">Параметры; <c>null</c> — по умолчанию.</param>
    public static ImmutableArray<PackIssue> Validate(IContentSource source, ContentPack pack, PackLoadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pack);
        var list = new IssueList();
        Validate(source, pack, options ?? new PackLoadOptions(), list);
        return list.ToImmutable();
    }

    /// <summary>Выполняет все правила и добавляет замечания в <paramref name="result"/>.</summary>
    internal static void Validate(IContentSource source, ContentPack pack, PackLoadOptions options, IssueList result)
    {
        CheckManifest(pack, result);
        BlockOrder order = CheckBlocks(pack, result);
        CheckWords(pack, order, result);
        CheckTrapPairs(pack, order, result);
        CheckSoundCards(pack, result);
        CheckPhrases(pack, result);
        CheckAudio(source, pack, options, result);
        CheckMedia(source, pack, result);
        CheckExerciseCatalog(pack, options, result);
    }

    // ---- pack.json ----

    private static void CheckManifest(ContentPack pack, IssueList result)
    {
        string file = pack.Directory + "/" + PackLoader.ManifestFile;
        PackManifest m = pack.Manifest;
        if (!IdPattern().IsMatch(m.Id))
        {
            result.Error(file, "id", "pack.id.invalid", $"pack id '{m.Id}' must match [a-z0-9][a-z0-9-]*");
        }

        string leaf = pack.Directory[(pack.Directory.LastIndexOf('/') + 1)..];
        if (!string.Equals(leaf, m.Id, StringComparison.Ordinal))
        {
            result.Error(file, "id", "pack.id.mismatch", $"pack id '{m.Id}' differs from its directory name '{leaf}'");
        }

        if (!VersionPattern().IsMatch(m.Version))
        {
            result.Error(file, "version", "pack.version.invalid", $"version '{m.Version}' must be MAJOR.MINOR.PATCH");
        }

        if (m.AudioCompleteness is not (PackManifest.AudioCompletenessFull or PackManifest.AudioCompletenessPartial))
        {
            result.Error(file, "audioCompleteness", "pack.audioCompleteness.unknown", $"audioCompleteness '{m.AudioCompleteness}' must be '{PackManifest.AudioCompletenessFull}' or '{PackManifest.AudioCompletenessPartial}'");
        }

        if (m.AudioAccents.IsEmpty)
        {
            result.Error(file, "audioAccents", "pack.accent.none", "audioAccents must list at least one accent");
        }
        else if (!m.AudioAccents.Contains(m.Accent, StringComparer.Ordinal))
        {
            result.Error(file, "accent", "pack.accent.notAvailable", $"accent '{m.Accent}' is not in audioAccents");
        }

        for (int i = 0; i < m.ComplexityClasses.Length; i++)
        {
            if (!ComplexityPattern().IsMatch(m.ComplexityClasses[i]))
            {
                result.Error(file, $"complexityClasses[{i}]", "pack.complexity.invalid", $"complexity class '{m.ComplexityClasses[i]}' must consist of V and C");
            }
        }

        CheckStyleId(m.Styles.Teach, "styles.teach");
        CheckStyleId(m.Styles.Print, "styles.print");
        for (int i = 0; i < m.Styles.Confusers.Length; i++)
        {
            CheckStyleId(m.Styles.Confusers[i], $"styles.confusers[{i}]");
        }

        void CheckStyleId(string value, string path)
        {
            if (!StyleId.TryParse(value, out _))
            {
                result.Error(file, path, "pack.style.invalid", $"'{value}' is not a valid style id");
            }
        }
    }

    // ---- blocks.json ----

    /// <summary>Блоки по порядку ввода и накопленные к каждому блоку наборы букв и графем.</summary>
    private sealed record BlockOrder(
        ImmutableArray<PackBlock> Ordered,
        ImmutableDictionary<string, ImmutableHashSet<string>> LettersUpTo,
        ImmutableDictionary<string, ImmutableHashSet<string>> GraphemesUpTo,
        ImmutableDictionary<string, ImmutableHashSet<string>> IntroducedBy,
        ImmutableDictionary<string, int> Weeks);

    private static BlockOrder CheckBlocks(ContentPack pack, IssueList result)
    {
        string path = pack.Directory + "/blocks.json";
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenWeeks = new Dictionary<int, string>();
        var letterOwner = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] kinds = ["letters", "digraphs", "graphemes"];
        string[] tags = ["friend", "trap"];

        for (int i = 0; i < pack.Blocks.Blocks.Length; i++)
        {
            PackBlock block = pack.Blocks.Blocks[i];
            string at = $"blocks[{i}]";
            if (!seenIds.Add(block.Id))
            {
                result.Error(path, at + ".id", "block.duplicate", $"block id '{block.Id}' is used twice");
            }

            if (seenWeeks.TryGetValue(block.NominalWeek, out string? other))
            {
                result.Error(path, at + ".nominalWeek", "block.week.duplicate", $"week {block.NominalWeek.ToString(CultureInfo.InvariantCulture)} is used by '{other}' and '{block.Id}'");
            }
            else
            {
                seenWeeks[block.NominalWeek] = block.Id;
            }

            if (!kinds.Contains(block.Kind, StringComparer.Ordinal))
            {
                result.Error(path, at + ".kind", "block.kind.unknown", $"unknown kind '{block.Kind}', expected one of: {string.Join(", ", kinds)}");
            }
            else if (block.Kind == "letters" && block.Letters.IsEmpty)
            {
                result.Error(path, at + ".letters", "block.letters.empty", $"block '{block.Id}' has kind 'letters' but no letters");
            }

            for (int j = 0; j < block.Letters.Length; j++)
            {
                BlockLetter letter = block.Letters[j];
                string letterAt = $"{at}.letters[{j}]";
                if (letter.Letter.Length != 1)
                {
                    result.Error(path, letterAt + ".char", "block.letter.format", $"letter '{letter.Letter}' must be one character");
                }
                else if (letterOwner.TryGetValue(letter.Letter, out string? owner))
                {
                    result.Error(path, letterAt + ".char", "block.letter.duplicate", $"letter '{letter.Letter}' is introduced by '{owner}' and again by '{block.Id}'");
                }
                else
                {
                    letterOwner[letter.Letter] = block.Id;
                }

                if (letter.Tag is not null && !tags.Contains(letter.Tag, StringComparer.Ordinal))
                {
                    result.Error(path, letterAt + ".tag", "block.letter.tag", $"unknown tag '{letter.Tag}', expected friend or trap");
                }
            }
        }

        ImmutableArray<PackBlock> ordered = [.. pack.Blocks.Blocks.OrderBy(b => b.NominalWeek)];
        var lettersUpTo = ImmutableDictionary.CreateBuilder<string, ImmutableHashSet<string>>(StringComparer.Ordinal);
        var graphemesUpTo = ImmutableDictionary.CreateBuilder<string, ImmutableHashSet<string>>(StringComparer.Ordinal);
        var introducedBy = ImmutableDictionary.CreateBuilder<string, ImmutableHashSet<string>>(StringComparer.Ordinal);
        var weeks = ImmutableDictionary.CreateBuilder<string, int>(StringComparer.Ordinal);
        ImmutableHashSet<string> letters = [];
        ImmutableHashSet<string> graphemes = [];
        foreach (PackBlock block in ordered)
        {
            ImmutableHashSet<string> own = [.. block.Letters.Select(l => l.Letter), .. block.Graphemes];
            letters = letters.Union(own.Where(g => g.Length == 1));
            graphemes = graphemes.Union(own.Where(g => g.Length > 1));
            lettersUpTo[block.Id] = letters;
            graphemesUpTo[block.Id] = graphemes;
            introducedBy[block.Id] = own;
            weeks[block.Id] = block.NominalWeek;
        }

        return new BlockOrder(ordered, lettersUpTo.ToImmutable(), graphemesUpTo.ToImmutable(), introducedBy.ToImmutable(), weeks.ToImmutable());
    }

    // ---- words ----

    private static void CheckWords(ContentPack pack, BlockOrder order, IssueList result)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var allWordIds = pack.Words.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        foreach (LoadedWords loaded in pack.WordFiles)
        {
            string file = loaded.Path;
            for (int i = 0; i < loaded.File.Words.Length; i++)
            {
                PackWord word = loaded.File.Words[i];
                string at = $"words[{i}]";
                if (!ids.Add(word.Id))
                {
                    result.Error(file, at + ".id", "word.duplicate", $"word id '{word.Id}' is used twice");
                }

                if (!order.LettersUpTo.ContainsKey(word.Block))
                {
                    result.Error(file, at + ".block", "word.block.unknown", $"unknown block '{word.Block}'");
                }

                foreach (string language in pack.Manifest.SupportLanguages)
                {
                    if (!word.Translation.TryGetValue(language, out string? text) || string.IsNullOrWhiteSpace(text))
                    {
                        result.Error(file, at + ".translation", "word.translation.missing", $"word '{word.Id}' has no translation into '{language}'");
                    }
                }

                if (word.Audio.IsEmpty)
                {
                    if (pack.Manifest.AudioCompleteness == PackManifest.AudioCompletenessPartial)
                    {
                        result.Warning(file, at + ".audio", "word.audio.empty", $"word '{word.Id}' has no audio key yet (the pack is marked audioCompleteness=partial)");
                    }
                    else
                    {
                        result.Error(file, at + ".audio", "word.audio.missing", $"word '{word.Id}' has no audio key");
                    }
                }

                for (int j = 0; j < word.Audio.Length; j++)
                {
                    CheckKeyFormat(word.Audio[j], "word", file, $"{at}.audio[{j}]", result);
                }

                for (int j = 0; j < word.Examples.Length; j++)
                {
                    CheckKeyFormat(word.Examples[j].Audio, "phrase", file, $"{at}.examples[{j}].audio", result);
                }

                if (!word.Imageable && !word.Images.IsEmpty)
                {
                    result.Error(file, at + ".images", "word.images.notImageable", $"word '{word.Id}' is marked imageable=false but has images");
                }

                if (word.Images.Length > MaxImagesPerWord)
                {
                    result.Error(file, at + ".images", "word.images.limit", $"at most {MaxImagesPerWord.ToString(CultureInfo.InvariantCulture)} images per word");
                }

                if (word.Examples.Length > MaxExamplesPerWord)
                {
                    result.Error(file, at + ".examples", "word.examples.limit", $"at most {MaxExamplesPerWord.ToString(CultureInfo.InvariantCulture)} examples per word");
                }

                for (int j = 0; j < word.MinimalPairs.Length; j++)
                {
                    if (!allWordIds.Contains(word.MinimalPairs[j]))
                    {
                        result.Error(file, $"{at}.minimalPairs[{j}]", "word.minimalPair.unknown", $"unknown word '{word.MinimalPairs[j]}'");
                    }
                }

                if (!WordTextPattern().IsMatch(word.Text))
                {
                    result.Error(file, at + ".text", "word.text.format", $"text '{word.Text}' must consist of Latin letters");
                    continue;
                }

                bool tiled = CheckGraphemeTiling(word, file, at, result);
                CheckLettersIntroduced(pack, order, word, file, at, result);
                if (tiled && word.Dictation && !word.Heart)
                {
                    CheckComplexity(pack, word, file, at, result);
                }
            }
        }
    }

    private static bool CheckGraphemeTiling(PackWord word, string file, string at, IssueList result)
    {
        var covered = new int[word.Text.Length];
        bool ok = true;
        for (int g = 0; g < word.Graphemes.Length; g++)
        {
            WordGrapheme grapheme = word.Graphemes[g];
            string gAt = $"{at}.graphemes[{g}]";
            string letters = grapheme.G.Replace("_", string.Empty, StringComparison.Ordinal);
            bool valid = !grapheme.At.IsEmpty && grapheme.At.Length == letters.Length
                && grapheme.At.All(x => x >= 0 && x < word.Text.Length);
            for (int k = 0; valid && k < letters.Length; k++)
            {
                valid = char.ToLowerInvariant(word.Text[grapheme.At[k]]) == char.ToLowerInvariant(letters[k]);
            }

            if (!valid)
            {
                result.Error(file, gAt, "word.grapheme.mismatch", $"grapheme '{grapheme.G}' does not match letters {FormatIndices(grapheme.At)} of '{word.Text}'");
                ok = false;
                continue;
            }

            foreach (int index in grapheme.At)
            {
                covered[index]++;
            }
        }

        if (ok && covered.Any(c => c != 1))
        {
            result.Error(file, at + ".graphemes", "word.grapheme.coverage", $"graphemes of '{word.Text}' must cover every letter exactly once");
            ok = false;
        }

        return ok;
    }

    private static string FormatIndices(ImmutableArray<int> indices) =>
        "[" + string.Join(", ", indices.Select(i => i.ToString(CultureInfo.InvariantCulture))) + "]";

    private static void CheckLettersIntroduced(ContentPack pack, BlockOrder order, PackWord word, string file, string at, IssueList result)
    {
        if (!order.LettersUpTo.TryGetValue(word.Block, out ImmutableHashSet<string>? letters))
        {
            return;
        }

        ImmutableHashSet<string> graphemes = order.GraphemesUpTo[word.Block];
        string[] missing = [.. word.Text.Select(c => char.ToLowerInvariant(c).ToString()).Distinct(StringComparer.Ordinal).Where(c => !letters.Contains(c))];
        if (missing.Length > 0)
        {
            result.Error(file, at + ".text", "word.letter.notIntroduced", $"word '{word.Id}' in block '{word.Block}' uses letters not introduced up to that block: {string.Join(", ", missing)}");
        }

        // Заглавная допустима, если она есть среди functionalCapitals (и неделя её ввода не позже блока слова) или в capitalGroups.
        // У групп недели нет (старт по шлюзу B6, §3.3) — для них достаточно, чтобы строчная буква была введена к блоку (проверено выше).
        int week = order.Weeks[word.Block];
        foreach (char capital in word.Text.Where(char.IsUpper).Distinct())
        {
            string c = capital.ToString();
            bool functional = pack.Blocks.FunctionalCapitals.Any(f => f.Letter == c && f.NominalWeek <= week);
            bool grouped = pack.Blocks.CapitalGroups.Any(g => g.Chars.Contains(c));
            if (!functional && !grouped)
            {
                result.Error(file, at + ".text", "word.capital.notIntroduced", $"capital '{c}' in word '{word.Id}' is not in functionalCapitals (by week {week.ToString(CultureInfo.InvariantCulture)}) or capitalGroups");
            }
        }

        for (int g = 0; g < word.Graphemes.Length; g++)
        {
            string grapheme = word.Graphemes[g].G;
            if (grapheme.Replace("_", string.Empty, StringComparison.Ordinal).Length > 1 && !graphemes.Contains(grapheme.ToLowerInvariant()))
            {
                result.Error(file, $"{at}.graphemes[{g}]", "word.grapheme.notIntroduced", $"grapheme '{grapheme}' is not introduced up to block '{word.Block}'");
            }
        }
    }

    private static void CheckComplexity(ContentPack pack, PackWord word, string file, string at, IssueList result)
    {
        if (word.Complexity is null)
        {
            result.Error(file, at + ".complexity", "word.complexity.missing", $"dictation word '{word.Id}' has no complexity class");
            return;
        }

        if (!pack.Manifest.ComplexityClasses.Contains(word.Complexity, StringComparer.Ordinal))
        {
            result.Error(file, at + ".complexity", "word.complexity.unknown", $"complexity '{word.Complexity}' is not in the pack's complexityClasses: {string.Join(", ", pack.Manifest.ComplexityClasses)}");
            return;
        }

        string computed = new([.. word.Graphemes.Select(g => Vowels.Contains(char.ToLowerInvariant(g.G[0]), StringComparison.Ordinal) ? 'V' : 'C')]);
        if (!string.Equals(computed, word.Complexity, StringComparison.Ordinal))
        {
            result.Error(file, at + ".complexity", "word.complexity.mismatch", $"word '{word.Id}' has graphemes of shape {computed} but complexity '{word.Complexity}'");
        }
    }

    // ---- traps ----

    private static void CheckTrapPairs(ContentPack pack, BlockOrder order, IssueList result)
    {
        string file = pack.Directory + "/traps.json";
        for (int i = 0; i < pack.Traps.PairsNotInOneBlock.Length; i++)
        {
            ImmutableArray<string> pair = pack.Traps.PairsNotInOneBlock[i];
            string at = $"pairsNotInOneBlock[{i}]";
            if (pair.Length != 2 || pair.Any(string.IsNullOrEmpty))
            {
                result.Error(file, at, "traps.pair.malformed", "a pair must consist of exactly two non-empty items");
                continue;
            }

            foreach (PackBlock block in order.Ordered)
            {
                ImmutableHashSet<string> own = order.IntroducedBy[block.Id];
                if (own.Contains(pair[0]) && own.Contains(pair[1]))
                {
                    result.Error(file, at, "traps.pair.sameBlock", $"trap pair '{pair[0]}|{pair[1]}' is introduced together in block '{block.Id}'");
                }
            }
        }
    }

    // ---- sound cards ----

    private static void CheckSoundCards(ContentPack pack, IssueList result)
    {
        string file = pack.Directory + "/sound-cards.json";
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < pack.SoundCards.Cards.Length; i++)
        {
            SoundCard card = pack.SoundCards.Cards[i];
            if (!ids.Add(card.Id))
            {
                result.Error(file, $"cards[{i}].id", "soundCard.duplicate", $"sound card id '{card.Id}' is used twice");
            }

            if (card.Graphemes.IsEmpty)
            {
                result.Error(file, $"cards[{i}].graphemes", "soundCard.graphemes.empty", $"sound card '{card.Id}' has no graphemes");
            }

            CheckKeyFormat(card.Audio, "phoneme", file, $"cards[{i}].audio", result);
        }
    }

    private static void CheckPhrases(ContentPack pack, IssueList result)
    {
        if (pack.Phrases is not { } phrases)
        {
            return;
        }

        string file = pack.Directory + "/phrases.json";
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < phrases.Phrases.Length; i++)
        {
            PackPhrase phrase = phrases.Phrases[i];
            if (!ids.Add(phrase.Id))
            {
                result.Error(file, $"phrases[{i}].id", "phrase.duplicate", $"phrase id '{phrase.Id}' is used twice");
            }

            CheckKeyFormat(phrase.Audio, "phrase", file, $"phrases[{i}].audio", result);
        }
    }

    private static void CheckKeyFormat(string key, string prefix, string file, string at, IssueList result)
    {
        if (!AudioKeyPattern().IsMatch(key) || !key.StartsWith(prefix + "/", StringComparison.Ordinal))
        {
            result.Error(file, at, "audio.key.format", $"audio key '{key}' must look like '{prefix}/<id>#vN'");
        }
    }

    // ---- полнота аудио ----

    private static void CheckAudio(IContentSource source, ContentPack pack, PackLoadOptions options, IssueList result)
    {
        if (pack.Audio is not { } manifest)
        {
            return;
        }

        string manifestFile = options.AudioManifestPath;
        var present = new HashSet<(string Key, string Accent)>();
        for (int i = 0; i < manifest.Clips.Length; i++)
        {
            AudioClip clip = manifest.Clips[i];
            if (!present.Add((clip.Key, clip.Accent)))
            {
                result.Error(manifestFile, $"clips[{i}]", "audio.clip.duplicate", $"clip '{clip.Key}' for accent '{clip.Accent}' is listed twice");
            }

            if (!pack.Manifest.AudioAccents.Contains(clip.Accent, StringComparer.Ordinal))
            {
                result.Warning(manifestFile, $"clips[{i}].accent", "audio.accent.unlisted", $"accent '{clip.Accent}' of clip '{clip.Key}' is not in the pack's audioAccents");
            }

            CheckClipFile(source, clip, options, manifestFile, i, result);
        }

        bool partial = pack.Manifest.AudioCompleteness == PackManifest.AudioCompletenessPartial;

        // Точные ключи (слова, фразы, карточки звука) и «основы» (фонемы, названия букв: подойдёт любая версия #vN).
        var exact = new List<(string Key, string File, string At)>();
        var wordKeys = new List<(string Key, string File, string At)>();
        var prefixes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (LoadedWords loaded in pack.WordFiles)
        {
            for (int i = 0; i < loaded.File.Words.Length; i++)
            {
                PackWord word = loaded.File.Words[i];
                wordKeys.AddRange(word.Audio.Select((k, j) => (k, loaded.Path, $"words[{i}].audio[{j}]")));
                exact.AddRange(word.Examples.Select((e, j) => (e.Audio, loaded.Path, $"words[{i}].examples[{j}].audio")));
                foreach (WordGrapheme grapheme in word.Graphemes)
                {
                    prefixes.Add("phoneme/" + grapheme.Ph + "#v");
                }
            }
        }

        string cardsFile = pack.Directory + "/sound-cards.json";
        exact.AddRange(pack.SoundCards.Cards.Select((c, i) => (c.Audio, cardsFile, $"cards[{i}].audio")));
        if (pack.Phrases is { } phrases)
        {
            exact.AddRange(phrases.Phrases.Select((p, i) => (p.Audio, pack.Directory + "/phrases.json", $"phrases[{i}].audio")));
        }

        foreach (PackBlock block in pack.Blocks.Blocks)
        {
            foreach (BlockLetter letter in block.Letters)
            {
                prefixes.Add("letterName/" + letter.Letter + "#v");
            }
        }

        foreach (string accent in pack.Manifest.AudioAccents)
        {
            // Ключи слов (words[].audio) ведёт импорт вместе с манифестом: запись обязана быть даже в неполном пакете.
            foreach ((string key, string file, string at) in wordKeys)
            {
                if (!present.Contains((key, accent)))
                {
                    result.Error(file, at, "audio.clip.missing", $"accent '{accent}' has no clip for key '{key}'");
                }
            }

            foreach ((string key, string file, string at) in exact)
            {
                if (!present.Contains((key, accent)))
                {
                    ReportMissingClip(result, partial, file, at, $"accent '{accent}' has no clip for key '{key}'");
                }
            }

            foreach (string prefix in prefixes)
            {
                if (!manifest.Clips.Any(c => c.Accent == accent && c.Key.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    ReportMissingClip(result, partial, manifestFile, string.Empty, $"accent '{accent}' has no clip for '{prefix}N'");
                }
            }
        }
    }

    private static void ReportMissingClip(IssueList result, bool partial, string file, string at, string message)
    {
        if (partial)
        {
            result.Warning(file, at, "audio.clip.pending", message + " (the pack is marked audioCompleteness=partial)");
        }
        else
        {
            result.Error(file, at, "audio.clip.missing", message);
        }
    }

    /// <summary>Запись манифеста ↔ файл: формат хеша всегда; наличие файла и совпадение хеша — при <see cref="PackLoadOptions.VerifyAudioFiles"/>.</summary>
    private static void CheckClipFile(IContentSource source, AudioClip clip, PackLoadOptions options, string manifestFile, int index, IssueList result)
    {
        string at = $"clips[{index.ToString(CultureInfo.InvariantCulture)}]";
        bool hashFormatOk = Sha256Pattern().IsMatch(clip.Sha256);
        if (!hashFormatOk)
        {
            result.Error(manifestFile, at + ".sha256", "audio.sha256.format", "sha256 must be 64 lowercase hex characters");
        }

        if (!options.VerifyAudioFiles)
        {
            return;
        }

        int slash = options.AudioManifestPath.LastIndexOf('/');
        string audioRoot = slash < 0 ? string.Empty : options.AudioManifestPath[..(slash + 1)];
        string path = audioRoot + clip.File;
        try
        {
            ContentPath.Validate(path);
        }
        catch (ArgumentException)
        {
            result.Error(manifestFile, at + ".file", "audio.file.path", $"'{clip.File}' is not a valid relative path");
            return;
        }

        if (!source.Exists(path))
        {
            result.Error(manifestFile, at + ".file", "audio.file.missing", $"clip '{clip.Key}': file '{path}' does not exist");
            return;
        }

        if (!hashFormatOk)
        {
            return;
        }

        string? actual = TryHashOf(source, path);
        if (actual is null)
        {
            result.Error(manifestFile, at + ".file", "file.unreadable", $"file '{path}' cannot be read");
        }
        else if (!string.Equals(actual, clip.Sha256, StringComparison.Ordinal))
        {
            result.Error(manifestFile, at + ".sha256", "audio.sha256.mismatch", $"clip '{clip.Key}': file '{path}' does not match its sha256");
        }
    }

    // ---- картинки и media.json (§3.3.1) ----

    private sealed record MediaReference(string File, string At, string Role, string Target, string Where);

    private static void CheckMedia(IContentSource source, ContentPack pack, IssueList result)
    {
        string mediaFile = pack.Directory + "/media.json";
        string[] roles = ["word", "mnemonic", "sound-card"];
        string[] origins = ["perplexity-search", "manual"];

        var references = new List<MediaReference>();
        foreach (LoadedWords loaded in pack.WordFiles)
        {
            for (int i = 0; i < loaded.File.Words.Length; i++)
            {
                PackWord word = loaded.File.Words[i];
                references.AddRange(word.Images.Select((p, j) => new MediaReference(p, $"words[{i}].images[{j}]", "word", word.Id, loaded.Path)));
                if (word.Mnemonic is { } mnemonic)
                {
                    references.Add(new MediaReference(mnemonic.Image, $"words[{i}].mnemonic.image", "mnemonic", word.Id, loaded.Path));
                }
            }
        }

        string cardsFile = pack.Directory + "/sound-cards.json";
        references.AddRange(pack.SoundCards.Cards.Select((c, i) => new MediaReference(c.Illustration, $"cards[{i}].illustration", "sound-card", c.Id, cardsFile)));

        var byFile = new Dictionary<string, List<(int Index, MediaEntry Entry)>>(StringComparer.Ordinal);
        for (int e = 0; e < pack.Media.Files.Length; e++)
        {
            MediaEntry described = pack.Media.Files[e];
            if (!byFile.TryGetValue(described.File, out List<(int Index, MediaEntry Entry)>? list))
            {
                byFile[described.File] = list = [];
            }

            list.Add((e, described));
        }

        // Повторы ищем без учёта регистра (на Windows и macOS Cat.svg и cat.svg — один файл); порядок диагностик — по ключу, не по обходу словаря.
        foreach (IGrouping<string, MediaEntry> group in pack.Media.Files.GroupBy(e => e.File, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            result.Error(mediaFile, "files", "media.entry.duplicate", $"file '{group.Key}' is described by {group.Count().ToString(CultureInfo.InvariantCulture)} entries (case-insensitive), expected exactly one");
        }

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (MediaReference reference in references)
        {
            referenced.Add(reference.File);
            if (!IsMediaPath(reference.File, out string? pathProblem))
            {
                result.Error(reference.Where, reference.At, pathProblem!, $"'{reference.File}' is not a valid media path: it must be relative, start with '{MediaPrefix}' and have one of the extensions {string.Join(", ", MediaExtensions)}");
                continue;
            }

            if (!byFile.TryGetValue(reference.File, out List<(int Index, MediaEntry Entry)>? entries))
            {
                result.Error(reference.Where, reference.At, "media.entry.missing", $"file '{reference.File}' is not described in media.json");
                continue;
            }

            (int entryIndex, MediaEntry entry) = entries[0];
            if (!string.Equals(entry.Role, reference.Role, StringComparison.Ordinal))
            {
                result.Error(mediaFile, $"files[{entryIndex.ToString(CultureInfo.InvariantCulture)}].role", "media.entry.role", $"file '{reference.File}' is used as '{reference.Role}' but described with role '{entry.Role}'");
            }

            string? target = reference.Role == "sound-card" ? entry.SoundCard : entry.Word;
            if (!string.Equals(target, reference.Target, StringComparison.Ordinal))
            {
                result.Error(mediaFile, $"files[{entryIndex.ToString(CultureInfo.InvariantCulture)}]", "media.entry.target", $"file '{reference.File}' belongs to '{reference.Target}' but media.json names '{target ?? "nothing"}'");
            }
        }

        for (int i = 0; i < pack.Media.Files.Length; i++)
        {
            MediaEntry entry = pack.Media.Files[i];
            string at = $"files[{i}]";
            if (!roles.Contains(entry.Role, StringComparer.Ordinal))
            {
                result.Error(mediaFile, at + ".role", "media.role.unknown", $"unknown role '{entry.Role}', expected one of: {string.Join(", ", roles)}");
            }

            if (!origins.Contains(entry.Origin, StringComparer.Ordinal))
            {
                result.Error(mediaFile, at + ".origin", "media.origin.unknown", $"unknown origin '{entry.Origin}', expected one of: {string.Join(", ", origins)}");
            }
            else if (entry.Origin == "perplexity-search" && string.IsNullOrWhiteSpace(entry.SourcePage))
            {
                result.Error(mediaFile, at + ".sourcePage", "media.sourcePage.missing", $"file '{entry.File}' comes from a search but has no sourcePage");
            }

            if (string.IsNullOrWhiteSpace(entry.License))
            {
                result.Error(mediaFile, at + ".license", "media.license.missing", $"file '{entry.File}' has an empty license");
            }
            else if (string.Equals(entry.License, "unknown", StringComparison.Ordinal))
            {
                result.Warning(mediaFile, at + ".license", "media.license.unknown", $"file '{entry.File}' has license 'unknown': replace it before the pack leaves the family (K16)");
            }

            if (!DateOnly.TryParseExact(entry.RetrievedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                result.Error(mediaFile, at + ".retrievedOn", "media.retrievedOn.format", $"'{entry.RetrievedOn}' must be a date yyyy-MM-dd");
            }

            bool hashFormatOk = Sha256Pattern().IsMatch(entry.Sha256);
            if (!hashFormatOk)
            {
                result.Error(mediaFile, at + ".sha256", "media.sha256.format", "sha256 must be 64 lowercase hex characters");
            }

            if (!referenced.Contains(entry.File))
            {
                result.Warning(mediaFile, at + ".file", "media.entry.orphan", $"file '{entry.File}' is described but not used by any word, mnemonic or sound card");
            }

            if (!IsMediaPath(entry.File, out string? entryProblem))
            {
                result.Error(mediaFile, at + ".file", entryProblem!, $"'{entry.File}' is not a valid media path: it must be relative, start with '{MediaPrefix}' and have one of the extensions {string.Join(", ", MediaExtensions)}");
            }
            else if (!source.Exists(entry.File))
            {
                result.Error(mediaFile, at + ".file", "media.file.missing", $"file '{entry.File}' does not exist");
            }
            else if (hashFormatOk)
            {
                string? actualHash = TryHashOf(source, entry.File);
                if (actualHash is null)
                {
                    result.Error(mediaFile, at + ".file", "file.unreadable", $"file '{entry.File}' cannot be read");
                }
                else if (!string.Equals(actualHash, entry.Sha256, StringComparison.Ordinal))
                {
                    result.Error(mediaFile, at + ".sha256", "media.sha256.mismatch", $"file '{entry.File}' does not match its sha256");
                }
            }
        }
    }

    private static bool IsMediaPath(string path, out string? code)
    {
        code = null;
        try
        {
            ContentPath.Validate(path);
        }
        catch (ArgumentException)
        {
            code = "media.path.invalid";
            return false;
        }

        if (!path.StartsWith(MediaPrefix, StringComparison.Ordinal))
        {
            code = "media.path.invalid";
            return false;
        }

        if (!MediaExtensions.Contains(Path.GetExtension(path), StringComparer.Ordinal))
        {
            code = "media.extension.unsupported";
            return false;
        }

        return true;
    }

    private static string? TryHashOf(IContentSource source, string path)
    {
        try
        {
            using Stream stream = source.Open(path);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ---- каталог E-кодов ----

    private static void CheckExerciseCatalog(ContentPack pack, PackLoadOptions options, IssueList result)
    {
        if (pack.Exercises is not { } catalog)
        {
            return;
        }

        string file = options.ExerciseCatalogPath;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < catalog.Codes.Length; i++)
        {
            string code = catalog.Codes[i];
            if (!ExerciseCodePattern().IsMatch(code))
            {
                result.Error(file, $"codes[{i}]", "exercises.code.format", $"exercise code '{code}' must look like E01 or E14a");
            }
            else if (!seen.Add(code))
            {
                result.Error(file, $"codes[{i}]", "exercises.code.duplicate", $"exercise code '{code}' is listed twice");
            }
        }

        // TODO(T1.12): реестр сценариев появится в T1.25 (Lesson.Exercises); до тех пор набор кодов сценариев передаёт вызывающий,
        // а при null сверка «каталог ↔ сценарии» пропускается.
        if (options.ScenarioCodes is { } scenarios)
        {
            foreach (string code in catalog.Codes.Where(c => !scenarios.Contains(c)))
            {
                result.Error(file, "codes", "exercises.scenario.missing", $"exercise '{code}' has no scenario");
            }

            foreach (string code in scenarios.Where(c => !seen.Contains(c)).Order(StringComparer.Ordinal))
            {
                result.Error(file, "codes", "exercises.scenario.unknown", $"scenario '{code}' is not in the exercise catalog");
            }
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[VC]+$")]
    private static partial Regex ComplexityPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex("^[A-Za-z]+$")]
    private static partial Regex WordTextPattern();

    [GeneratedRegex(@"^[A-Za-z]+/[^/#\s]+#v[1-9][0-9]*$")]
    private static partial Regex AudioKeyPattern();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex(@"^E\d{2}[a-z]?$")]
    private static partial Regex ExerciseCodePattern();
}
