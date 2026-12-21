using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using PenForLang.Application.Storage;

namespace PenForLang.Infrastructure.Storage;

/// <summary>Один файл миграции <c>V{NNNN}__{name}.sql</c> с контрольной суммой (SHA-256 текста с LF вместо CRLF).</summary>
internal sealed record MigrationScript(int Version, string Name, string Sql)
{
    public string Checksum => Hash(Sql);

    public static string Hash(string sql) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql.Replace("\r\n", "\n", StringComparison.Ordinal))));

    /// <summary>Миграции, встроенные в сборку, по возрастанию версии. Номера обязаны идти подряд с 1.</summary>
    public static IReadOnlyList<MigrationScript> Embedded()
    {
        Assembly assembly = typeof(MigrationScript).Assembly;
        var scripts = new List<MigrationScript>();
        foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith("Migrations/", StringComparison.Ordinal)))
        {
            string file = resource["Migrations/".Length..];
            string[] parts = Path.GetFileNameWithoutExtension(file).Split("__", 2);
            if (parts.Length != 2 || parts[0].Length < 2 || parts[0][0] != 'V'
                || !int.TryParse(parts[0].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int version))
            {
                throw new StorageException($"Migration resource '{resource}' does not match V{{NNNN}}__{{name}}.sql.");
            }

            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            scripts.Add(new MigrationScript(version, parts[1], reader.ReadToEnd()));
        }

        scripts.Sort((a, b) => a.Version.CompareTo(b.Version));
        for (int i = 0; i < scripts.Count; i++)
        {
            if (scripts[i].Version != i + 1)
            {
                throw new StorageException($"Embedded migrations must be numbered 1..N without gaps; found V{scripts[i].Version} at position {i + 1}.");
            }
        }

        return scripts;
    }
}
