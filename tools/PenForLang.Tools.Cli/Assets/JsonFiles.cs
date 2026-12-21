using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Чтение и детерминированная запись JSON файлов контента: отступ 2 пробела, LF, UTF-8 без BOM, порядок ключей сохраняется.</summary>
public static class JsonFiles
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = false };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = false,
    };

    /// <summary>Читает файл (комментарии допускаются).</summary>
    public static JsonNode Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        return JsonNode.Parse(bytes, NodeOptions, DocumentOptions)
            ?? throw new InvalidDataException($"'{path}' contains JSON null.");
    }

    /// <summary>Текст, который запишет <see cref="Write"/>: тот же JSON, отступы и LF, строка в конце.</summary>
    public static string Serialize(JsonNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.ToJsonString(WriteOptions) + "\n";
    }

    /// <summary>Записывает файл, только если содержимое изменилось; возвращает <c>true</c>, если файл записан.</summary>
    public static bool WriteIfChanged(string path, JsonNode node)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(Serialize(node));
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return true;
    }
}
