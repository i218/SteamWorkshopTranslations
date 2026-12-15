using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed record Translation(string Language, string Title, string Description);

internal static class TranslationInput
{
    internal static readonly string[] DefaultInspectionLanguages = ["english", "russian", "schinese"];
    internal static readonly string[] Languages =
    [
        .. DefaultInspectionLanguages,
        "arabic", "brazilian", "bulgarian", "czech", "danish", "dutch", "finnish",
        "french", "german", "greek", "hungarian", "indonesian", "italian", "japanese",
        "koreana", "latam", "malay", "norwegian", "polish", "portuguese", "romanian",
        "spanish", "swedish", "tchinese", "thai", "turkish", "ukrainian", "vietnamese"
    ];
    internal static readonly UTF8Encoding Utf8 = new(false, true);
    private const int TitleLimit = Steamworks.Constants.k_cchPublishedDocumentTitleMax - 1;
    private const int DescriptionLimit = Steamworks.Constants.k_cchPublishedDocumentDescriptionMax - 1;

    public static IReadOnlyList<Translation> Load(string directory, string? englishTitle)
    {
        var manifest = Path.Combine(directory, "localizations.json");
        string manifestText;
        try
        {
            manifestText = Decode(File.ReadAllBytes(manifest));
        }
        catch (FileNotFoundException)
        {
            if (englishTitle is null)
                throw new InputException("Для папки без localizations.json укажите --title с английским названием.");

            var otherLanguage = Languages.Skip(1).FirstOrDefault(code => File.Exists(Path.Combine(directory, code + ".txt")));
            if (otherLanguage is not null)
                throw new InputException($"Для {otherLanguage}.txt и других переводов требуется localizations.json.");

            return [Read(directory, "english", englishTitle, "english.txt", null)];
        }

        if (englishTitle is not null)
            throw new InputException("Параметр --title применяется только к папкам без localizations.json.");

        using var document = JsonDocument.Parse(manifestText);
        var root = Properties(document.RootElement, "localizations.json", "primaryLanguage", "languages");
        if (RequiredString(root, "primaryLanguage") != "english")
            throw new InputException("Поддерживаемый primaryLanguage — english.");

        var languages = Properties(Required(root, "languages"), "languages", Languages);
        if (languages.Count == 0)
            throw new InputException("В languages нужен хотя бы один перевод.");
        var entries = new List<Translation>();
        foreach (var language in Languages)
        {
            if (!languages.TryGetValue(language, out var entry))
                continue;
            var fields = Properties(entry, language, "title", "descriptionFile", "sha256");
            entries.Add(Read(directory, language, RequiredString(fields, "title"),
                RequiredString(fields, "descriptionFile"),
                fields.ContainsKey("sha256") ? RequiredString(fields, "sha256") : null));
        }
        return entries;
    }

    private static Translation Read(string directory, string language, string title, string file, string? sha256)
    {
        if (string.IsNullOrWhiteSpace(file) || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !string.Equals(Path.GetExtension(file), ".txt", StringComparison.OrdinalIgnoreCase))
            throw new InputException($"{language}: descriptionFile должен быть именем .txt в той же папке.");

        var path = Path.Combine(directory, file);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InputException($"{language}: descriptionFile указывает на ссылку.");

        var bytes = File.ReadAllBytes(path);
        if (sha256 is not null && !Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InputException($"{language}: SHA-256 описания не совпадает с localizations.json.");

        var description = Decode(bytes);
        Validate(title, TitleLimit, language, "название");
        Validate(description, DescriptionLimit, language, "описание");
        return new Translation(language, title, description);
    }

    private static string Decode(ReadOnlySpan<byte> bytes) =>
        Utf8.GetString(bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes);

    private static void Validate(string value, int limit, string language, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\0'))
            throw new InputException($"{language}: пустое поле или символ NUL ({field}).");
        if (Utf8.GetByteCount(value) > limit)
            throw new InputException($"{language}: {field} превышает {limit} байт UTF-8.");
    }

    private static Dictionary<string, JsonElement> Properties(JsonElement element, string label, params string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InputException($"{label}: ожидается объект JSON.");
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name) || !fields.TryAdd(property.Name, property.Value))
                throw new InputException($"{label}: неизвестный или повторный ключ «{property.Name}».");
        }
        return fields;
    }

    private static JsonElement Required(Dictionary<string, JsonElement> fields, string name) =>
        fields.TryGetValue(name, out var value) ? value : throw new InputException($"Отсутствует ключ «{name}».");

    private static string RequiredString(Dictionary<string, JsonElement> fields, string name)
    {
        var value = Required(fields, name);
        return value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new InputException($"«{name}»: ожидается строка.");
    }
}

internal sealed class InputException(string message) : Exception(message);
