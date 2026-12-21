using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PenForLang.Curriculum.Pack;

// Модель контент-пакета по ARCHITECTURE.md §3.3 (v1.3). Записи читаются строго: неизвестное свойство, отсутствие
// обязательного и null в ненулевом поле — ошибки (JsonSerializerOptions в PackLoader). Тип — только данные, без логики.
// Статус: v1-draft (как и остальные контракты T0.9a); изменение формы — через оркестратора.

/// <summary>Манифест пакета <c>pack.json</c> (<c>pfl.pack/1</c>).</summary>
public sealed record PackManifest
{
    /// <summary>Идентификатор формата (<see cref="PackSchemas.Pack"/>).</summary>
    public required string Schema { get; init; }

    /// <summary>Идентификатор пакета; совпадает с именем каталога <c>packs/&lt;id&gt;</c>.</summary>
    public required string Id { get; init; }

    /// <summary>Версия пакета <c>MAJOR.MINOR.PATCH</c>.</summary>
    public required string Version { get; init; }

    /// <summary>Уровень курса (1 — основной).</summary>
    public required int Level { get; init; }

    /// <summary>Язык изучения (<c>en</c>).</summary>
    public required string TargetLanguage { get; init; }

    /// <summary>Языки поддержки (<c>ru</c>): для каждого у слова обязан быть перевод.</summary>
    public required ImmutableArray<string> SupportLanguages { get; init; }

    /// <summary>Акцент по умолчанию (<c>en-GB</c>); обязан входить в <see cref="AudioAccents"/>.</summary>
    public required string Accent { get; init; }

    /// <summary>Доступные аудио-наборы: для каждого акцента проверяется полнота манифеста.</summary>
    public required ImmutableArray<string> AudioAccents { get; init; }

    /// <summary>Стили, на которые ссылается пакет (по id).</summary>
    public required PackStyles Styles { get; init; }

    /// <summary>Зависимости от других пакетов (<c>core-en-ru&gt;=1.1</c>).</summary>
    public required ImmutableArray<string> Requires { get; init; }

    /// <summary>
    /// Допустимые классы сложности слов (данные пакета, а не код; М прил. A): <c>VC</c>, <c>CVC</c>, <c>VCC</c>, <c>CVCC</c>,
    /// <c>CCVC</c>, <c>CCVCC</c> … Класс — форма слова по графемам: <c>V</c> — графема на гласную, <c>C</c> — на согласную.
    /// </summary>
    public required ImmutableArray<string> ComplexityClasses { get; init; }

    /// <summary>Файлы пакета относительно его каталога; допускается <c>*</c> в имени последнего сегмента (<c>words/*.json</c>).</summary>
    public required ImmutableArray<string> Files { get; init; }

    /// <summary>
    /// Полнота аудио: <see cref="AudioCompletenessFull"/> (по умолчанию) — клип нужен для каждого ключа, фонемы и названия буквы;
    /// <see cref="AudioCompletenessPartial"/> — пакет собирается постепенно (релиз 0.0.1: звук приносит владелец): недостающее аудио —
    /// предупреждение, а не ошибка. Ключи из <c>words[].audio</c> и в этом режиме обязаны иметь запись в манифесте.
    /// </summary>
    public string AudioCompleteness { get; init; } = AudioCompletenessFull;

    /// <summary>Значение <see cref="AudioCompleteness"/>: полный набор.</summary>
    public const string AudioCompletenessFull = "full";

    /// <summary>Значение <see cref="AudioCompleteness"/>: пакет неполон, недостающее аудио — предупреждение.</summary>
    public const string AudioCompletenessPartial = "partial";
}

/// <summary>Ссылки пакета на стили.</summary>
public sealed record PackStyles
{
    /// <summary>Стиль обучения (прописной).</summary>
    public required string Teach { get; init; }

    /// <summary>Печатный стиль.</summary>
    public required string Print { get; init; }

    /// <summary>Стили-«двойники» для различения (<c>ru-propis</c>).</summary>
    public required ImmutableArray<string> Confusers { get; init; }
}

/// <summary>Файл <c>blocks.json</c> (<c>pfl.blocks/1</c>).</summary>
public sealed record BlocksFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Блоки курса.</summary>
    public required ImmutableArray<PackBlock> Blocks { get; init; }

    /// <summary>Группы заглавных ZB (необязательно).</summary>
    public ImmutableArray<CapitalGroup> CapitalGroups { get; init; } = [];

    /// <summary>Функциональные заглавные (необязательно).</summary>
    public ImmutableArray<FunctionalCapital> FunctionalCapitals { get; init; } = [];
}

/// <summary>Блок: буквы или графемы, вводимые вместе.</summary>
public sealed record PackBlock
{
    /// <summary>Идентификатор блока (<c>B1</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Номинальная неделя ввода; порядок блоков — по ней.</summary>
    public required int NominalWeek { get; init; }

    /// <summary>Вид: <c>letters</c>, <c>digraphs</c>, <c>graphemes</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>Вводимые буквы (для <c>letters</c>).</summary>
    public ImmutableArray<BlockLetter> Letters { get; init; } = [];

    /// <summary>Семейства соединений блока.</summary>
    public ImmutableArray<string> JoinFamilies { get; init; } = [];

    /// <summary>Графемы, вводимые блоком.</summary>
    public ImmutableArray<string> Graphemes { get; init; } = [];

    /// <summary>Слова-«сердца» блока.</summary>
    public ImmutableArray<string> HeartWords { get; init; } = [];
}

/// <summary>Буква блока с необязательным тегом.</summary>
public sealed record BlockLetter
{
    /// <summary>Буква (один символ).</summary>
    [JsonPropertyName("char")]
    public required string Letter { get; init; }

    /// <summary>Тег: <c>friend</c> или <c>trap</c>; <c>null</c> — без тега.</summary>
    public string? Tag { get; init; }
}

/// <summary>Группа заглавных букв (ZB).</summary>
public sealed record CapitalGroup
{
    /// <summary>Идентификатор группы.</summary>
    public required string Id { get; init; }

    /// <summary>Заглавные буквы группы.</summary>
    public required ImmutableArray<string> Chars { get; init; }
}

/// <summary>Функциональная заглавная (например, <c>I</c>) и неделя её ввода.</summary>
public sealed record FunctionalCapital
{
    /// <summary>Буква.</summary>
    [JsonPropertyName("char")]
    public required string Letter { get; init; }

    /// <summary>Номинальная неделя.</summary>
    public required int NominalWeek { get; init; }
}

/// <summary>Файл <c>phrases.json</c> (<c>pfl.phrases/1</c>): фразы-рамки и предложения. Проверяется только аудио и уникальность id; остальное — T1.15.</summary>
public sealed record PhrasesFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Фразы.</summary>
    public required ImmutableArray<PackPhrase> Phrases { get; init; }
}

/// <summary>Фраза пакета.</summary>
public sealed record PackPhrase
{
    /// <summary>Идентификатор.</summary>
    public required string Id { get; init; }

    /// <summary>Текст на изучаемом языке.</summary>
    public required string En { get; init; }

    /// <summary>Ключ аудио (<c>phrase/a-cat-on-a-mat#v1</c>).</summary>
    public required string Audio { get; init; }

    /// <summary>Переводы по языкам поддержки (необязательно; показывается ребёнку).</summary>
    public ImmutableDictionary<string, string> Translation { get; init; } = ImmutableDictionary<string, string>.Empty;
}

/// <summary>Файл слов блока <c>words/block-NN.json</c> (<c>pfl.words/1</c>). Обёртка <c>{schema, words}</c> — решение T1.12 (в §3.3 показан только элемент).</summary>
public sealed record WordsFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Слова.</summary>
    public required ImmutableArray<PackWord> Words { get; init; }
}

/// <summary>Запись слова (§3.3, поля v1.3).</summary>
public sealed record PackWord
{
    /// <summary>Идентификатор слова.</summary>
    public required string Id { get; init; }

    /// <summary>Написание латинскими буквами: строчные; заглавные допустимы для имён и «I» (functionalCapitals / capitalGroups блока).</summary>
    public required string Text { get; init; }

    /// <summary>Разбиение на графемы.</summary>
    public required ImmutableArray<WordGrapheme> Graphemes { get; init; }

    /// <summary>Блок, в котором слово вводится.</summary>
    public required string Block { get; init; }

    /// <summary>Переводы по языкам поддержки.</summary>
    public required ImmutableDictionary<string, string> Translation { get; init; }

    /// <summary>Темы (категории для трека словаря).</summary>
    public required ImmutableArray<string> Themes { get; init; }

    /// <summary>Слово-«сердце» (нерегулярное).</summary>
    public required bool Heart { get; init; }

    /// <summary>
    /// Класс сложности из <see cref="PackManifest.ComplexityClasses"/>. Обязателен и сверяется с графемами только у слов для диктанта
    /// (<see cref="Dictation"/> = <c>true</c>), не являющихся <see cref="Heart"/>; у остальных может отсутствовать или не совпадать.
    /// </summary>
    public string? Complexity { get; init; }

    /// <summary>Ключи аудио слова (<c>word/cat#v1</c>).</summary>
    public required ImmutableArray<string> Audio { get; init; }

    /// <summary>Пути картинок (0–3) относительно корня контента; пустой массив — явное «картинки нет».</summary>
    public required ImmutableArray<string> Images { get; init; }

    /// <summary>
    /// <c>false</c> — слово служебное, изобразить его нельзя (<c>at</c>, <c>and</c> …): картинка к нему — ошибка
    /// (<c>word.images.notImageable</c>), а «картинки ещё нет» для него не недостача. По умолчанию <c>true</c>.
    /// </summary>
    public bool Imageable { get; init; } = true;

    /// <summary>Фразы-примеры (0–3).</summary>
    public required ImmutableArray<WordExample> Examples { get; init; }

    /// <summary>Ассоциация E41 или <c>null</c>.</summary>
    public required WordMnemonic? Mnemonic { get; init; }

    /// <summary>Слова минимальных пар (id).</summary>
    public ImmutableArray<string> MinimalPairs { get; init; } = [];

    /// <summary>Набор E32.</summary>
    public string? VowelSet { get; init; }

    /// <summary>Двойник чтения на русском.</summary>
    public string? ReadingTwinRu { get; init; }

    /// <summary><c>false</c> — слово только для чтения, не для диктанта.</summary>
    public required bool Dictation { get; init; }
}

/// <summary>Графема слова: буквы <see cref="At"/> читаются как фонема <see cref="Ph"/>.</summary>
public sealed record WordGrapheme
{
    /// <summary>Графема (<c>c</c>, <c>sh</c>, <c>a_e</c>).</summary>
    public required string G { get; init; }

    /// <summary>Индексы букв слова.</summary>
    public required ImmutableArray<int> At { get; init; }

    /// <summary>Фонема (IPA).</summary>
    public required string Ph { get; init; }
}

/// <summary>Фраза-пример слова.</summary>
public sealed record WordExample
{
    /// <summary>Текст на изучаемом языке.</summary>
    public required string En { get; init; }

    /// <summary>Ключ аудио (<c>phrase/cat-1#v1</c>).</summary>
    public required string Audio { get; init; }
}

/// <summary>Ассоциация E41: картинка-сцена и русская фраза (данные пакета, не строка локализации).</summary>
public sealed record WordMnemonic
{
    /// <summary>Путь картинки относительно корня контента.</summary>
    public required string Image { get; init; }

    /// <summary>Русская фраза.</summary>
    public required string Ru { get; init; }
}

/// <summary>Файл <c>traps.json</c> (<c>pfl.traps/1</c>).</summary>
public sealed record TrapsFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Захват при письме (звук → кириллическая буква, на что похожа).</summary>
    public ImmutableArray<WritingCapture> WritingCapture { get; init; } = [];

    /// <summary>Буквы-ловушки.</summary>
    public ImmutableArray<string> TrapLetters { get; init; } = [];

    /// <summary>Похожие латинские пары.</summary>
    public ImmutableArray<ImmutableArray<string>> LatinPairs { get; init; } = [];

    /// <summary>Пары, которые нельзя вводить в одном блоке (М D34).</summary>
    public required ImmutableArray<ImmutableArray<string>> PairsNotInOneBlock { get; init; }

    /// <summary>Моторные подсказки (<c>b|d</c> → ключ).</summary>
    public ImmutableDictionary<string, string> MotorCues { get; init; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>Двойники чтения.</summary>
    public ImmutableArray<ReadingTwin> ReadingTwins { get; init; } = [];

    /// <summary>Минимальные пары.</summary>
    public MinimalPairSets? MinimalPairs { get; init; }
}

/// <summary>Запись захвата при письме.</summary>
public sealed record WritingCapture
{
    /// <summary>Звук (IPA).</summary>
    public required string Sound { get; init; }

    /// <summary>Целевая графема.</summary>
    public required string Target { get; init; }

    /// <summary>Кириллическая буква-двойник.</summary>
    public required string Cyrillic { get; init; }

    /// <summary>На какую латинскую букву похожа или <c>null</c>.</summary>
    public required string? LooksLike { get; init; }
}

/// <summary>Двойник чтения: слово читается как русское.</summary>
public sealed record ReadingTwin
{
    /// <summary>Английское слово.</summary>
    public required string Word { get; init; }

    /// <summary>Русское слово.</summary>
    public required string Ru { get; init; }
}

/// <summary>Наборы минимальных пар.</summary>
public sealed record MinimalPairSets
{
    /// <summary>Пары для письма.</summary>
    public ImmutableArray<ImmutableArray<string>> Writing { get; init; } = [];

    /// <summary>Пары для слуха.</summary>
    public ImmutableArray<ImmutableArray<string>> Phonetic { get; init; } = [];
}

/// <summary>Файл <c>sound-cards.json</c> (<c>pfl.sound-cards/1</c>); обёртка <c>{schema, cards}</c> — решение T1.12.</summary>
public sealed record SoundCardsFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Карточки.</summary>
    public required ImmutableArray<SoundCard> Cards { get; init; }
}

/// <summary>Карточка звука E40.</summary>
public sealed record SoundCard
{
    /// <summary>Идентификатор.</summary>
    public required string Id { get; init; }

    /// <summary>Графемы карточки.</summary>
    public required ImmutableArray<string> Graphemes { get; init; }

    /// <summary>Фонема (IPA).</summary>
    public required string Phoneme { get; init; }

    /// <summary>Путь рисунка относительно корня контента.</summary>
    public required string Illustration { get; init; }

    /// <summary>Ключ аудио звука (<c>phoneme/θ#v1</c>).</summary>
    public required string Audio { get; init; }

    /// <summary>Ключ подписи в локали.</summary>
    public required string CaptionKey { get; init; }
}

/// <summary>Файл <c>media.json</c> (<c>pfl.media/1</c>); обёртка <c>{schema, files}</c> — решение T1.12.</summary>
public sealed record MediaFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Записи — по одной на файл.</summary>
    public required ImmutableArray<MediaEntry> Files { get; init; }
}

/// <summary>Запись о медиафайле: чей он и откуда (§3.3.1).</summary>
public sealed record MediaEntry
{
    /// <summary>Путь относительно корня контента.</summary>
    public required string File { get; init; }

    /// <summary>Роль: <c>word</c>, <c>mnemonic</c>, <c>sound-card</c>.</summary>
    public required string Role { get; init; }

    /// <summary>Слово (роли <c>word</c> и <c>mnemonic</c>).</summary>
    public string? Word { get; init; }

    /// <summary>Карточка звука (роль <c>sound-card</c>).</summary>
    public string? SoundCard { get; init; }

    /// <summary>SHA-256 содержимого, 64 hex-символа в нижнем регистре.</summary>
    [JsonPropertyName("sha256")]
    public required string Sha256 { get; init; }

    /// <summary>Происхождение: <c>perplexity-search</c> или <c>manual</c>.</summary>
    public required string Origin { get; init; }

    /// <summary>Страница-источник (обязательна для <c>perplexity-search</c>).</summary>
    public string? SourcePage { get; init; }

    /// <summary>URL картинки.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Поисковый запрос.</summary>
    public string? Query { get; init; }

    /// <summary>Лицензия: <c>CC0</c>, <c>CC-BY-4.0</c>, <c>own</c>, <c>unknown</c> …</summary>
    public required string License { get; init; }

    /// <summary>Атрибуция (для CC BY).</summary>
    public string? Attribution { get; init; }

    /// <summary>Дата получения <c>yyyy-MM-dd</c>.</summary>
    public required string RetrievedOn { get; init; }

    /// <summary>Кто выбрал (<c>human</c>).</summary>
    public string? PickedBy { get; init; }
}

/// <summary>Манифест аудио <c>audio/manifest.json</c> (<c>pfl.audio-manifest/1</c>); обёртка <c>{schema, clips}</c> — решение T1.12.</summary>
public sealed record AudioManifest
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Клипы.</summary>
    public required ImmutableArray<AudioClip> Clips { get; init; }
}

/// <summary>Запись манифеста аудио (§3.3). Ключ не содержит акцента; акцент — поле записи.</summary>
public sealed record AudioClip
{
    /// <summary>Ключ (<c>word/cat#v1</c>).</summary>
    public required string Key { get; init; }

    /// <summary>Файл относительно <c>audio/</c>.</summary>
    public required string File { get; init; }

    /// <summary>Акцент набора (<c>en-GB</c>).</summary>
    public required string Accent { get; init; }

    /// <summary>Язык.</summary>
    public required string Lang { get; init; }

    /// <summary>Голос (<c>tts:…</c> или <c>rec:…</c>).</summary>
    public required string Voice { get; init; }

    /// <summary>Вид клипа (<c>word</c>, <c>phoneme</c> …).</summary>
    public required string Kind { get; init; }

    /// <summary>Длительность, мс; <c>null</c> — не измерена (импорт знает её только для WAV).</summary>
    public int? DurationMs { get; init; }

    /// <summary>Громкость, LUFS; <c>null</c> — не измерена (импорт 0.0.1 громкость не измеряет).</summary>
    public double? Lufs { get; init; }

    /// <summary>SHA-256 файла.</summary>
    [JsonPropertyName("sha256")]
    public required string Sha256 { get; init; }

    /// <summary>Источник (<c>tts-build</c>, <c>human-recording</c>).</summary>
    public required string Source { get; init; }

    /// <summary>Лицензия.</summary>
    public required string License { get; init; }
}

/// <summary>Каталог кодов упражнений <c>content/exercises/catalog.json</c> (<c>pfl.exercise-catalog/1</c>; §5.5). Лежит вне пакета, в корне контента.</summary>
public sealed record ExerciseCatalogFile
{
    /// <summary>Идентификатор формата.</summary>
    public required string Schema { get; init; }

    /// <summary>Коды методики (<c>E01</c>, <c>E14a</c> …).</summary>
    public required ImmutableArray<string> Codes { get; init; }
}

/// <summary>Идентификаторы форматов файлов пакета.</summary>
public static class PackSchemas
{
    /// <summary><c>pack.json</c>.</summary>
    public const string Pack = "pfl.pack/1";

    /// <summary><c>blocks.json</c>.</summary>
    public const string Blocks = "pfl.blocks/1";

    /// <summary><c>words/*.json</c>.</summary>
    public const string Words = "pfl.words/1";

    /// <summary><c>traps.json</c>.</summary>
    public const string Traps = "pfl.traps/1";

    /// <summary><c>sound-cards.json</c>.</summary>
    public const string SoundCards = "pfl.sound-cards/1";

    /// <summary><c>media.json</c>.</summary>
    public const string Media = "pfl.media/1";

    /// <summary><c>audio/manifest.json</c>.</summary>
    public const string AudioManifest = "pfl.audio-manifest/1";

    /// <summary><c>exercises/catalog.json</c>.</summary>
    public const string Exercises = "pfl.exercise-catalog/1";

    /// <summary><c>phrases.json</c>.</summary>
    public const string Phrases = "pfl.phrases/1";
}

/// <summary>Загруженный контент-пакет.</summary>
public sealed record ContentPack
{
    /// <summary>Каталог пакета относительно корня контента (<c>packs/core-en-ru</c>).</summary>
    public required string Directory { get; init; }

    /// <summary>Манифест.</summary>
    public required PackManifest Manifest { get; init; }

    /// <summary>Блоки.</summary>
    public required BlocksFile Blocks { get; init; }

    /// <summary>Слова всех блоков с путём файла-источника (порядок: по пути файла, внутри файла — как записано).</summary>
    public required ImmutableArray<LoadedWords> WordFiles { get; init; }

    /// <summary>Ловушки.</summary>
    public required TrapsFile Traps { get; init; }

    /// <summary>Карточки звука (пустой файл, если <c>sound-cards.json</c> не используется).</summary>
    public required SoundCardsFile SoundCards { get; init; }

    /// <summary>Метаданные медиа.</summary>
    public required MediaFile Media { get; init; }

    /// <summary>Манифест аудио или <c>null</c>, если файла нет (тогда в замечаниях <c>audio.manifest.missing</c>).</summary>
    public required AudioManifest? Audio { get; init; }

    /// <summary>Фразы пакета или <c>null</c>, если <c>phrases.json</c> не используется.</summary>
    public required PhrasesFile? Phrases { get; init; }

    /// <summary>Каталог кодов упражнений или <c>null</c>.</summary>
    public required ExerciseCatalogFile? Exercises { get; init; }

    /// <summary>Все слова пакета.</summary>
    public IEnumerable<PackWord> Words => WordFiles.SelectMany(f => f.File.Words);
}

/// <summary>Файл слов вместе с путём.</summary>
/// <param name="Path">Путь файла относительно корня контента.</param>
/// <param name="File">Содержимое.</param>
public sealed record LoadedWords(string Path, WordsFile File);
