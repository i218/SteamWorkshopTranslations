using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

const ulong Id = 123456789;
const string Body = "[b]Line[/b]\r\n\r\n[sup]测试 — ё[/sup]  \n";

var temp = Directory.CreateTempSubdirectory("workshop-translations-");
try
{
    var path = temp.FullName;
    var english = Path.Combine(path, "english.txt");
    var manifest = Path.Combine(path, "localizations.json");
    byte[] englishBytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Body)];
    File.WriteAllBytes(english, englishBytes);

    Throws<InputException>(() => TranslationInput.Load(path, null), "English-only requires title");
    var only = TranslationInput.Load(path, "Synthetic title").Single();
    Equal(Body, only.Description, "BOM, CRLF, LF, trailing spaces and BBCode");
    File.WriteAllText(Path.Combine(path, "russian.txt"), "Русское описание\r\n");
    File.WriteAllText(Path.Combine(path, "schinese.txt"), "中文描述\n");
    Throws<InputException>(() => TranslationInput.Load(path, "Title"), "Orphan translation file");

    var metadata = new
    {
        primaryLanguage = "english",
        languages = new Dictionary<string, object>
        {
            ["schinese"] = new { title = "标题", descriptionFile = "schinese.txt" },
            ["russian"] = new { title = "Русское название", descriptionFile = "russian.txt" },
            ["english"] = new { title = "Synthetic title", descriptionFile = "english.txt",
                sha256 = Convert.ToHexString(SHA256.HashData(englishBytes)) }
        }
    };
    var json = JsonSerializer.Serialize(metadata);
    File.WriteAllText(manifest, json);
    var translations = TranslationInput.Load(path, null);
    Equal("english,russian,schinese", string.Join(',', translations.Select(x => x.Language)), "Language order");
    Equal(only, translations[0], "English remains byte-faithful after decode");
    Equal("中文描述\n", translations[2].Description, "File content");
    Throws<InputException>(() => TranslationInput.Load(path, "Other title"), "Unexpected override");

    File.WriteAllText(Path.Combine(path, "ukrainian.txt"), "Український опис\r\n");
    const string ukrainianOnly = """
        {"primaryLanguage":"english","languages":{"ukrainian":{"title":"Назва","descriptionFile":"ukrainian.txt"}}}
        """;
    File.WriteAllText(manifest, ukrainianOnly);
    var additional = TranslationInput.Load(path, null);
    Equal("ukrainian", additional.Single().Language, "Additional language without an English file in the manifest");
    File.WriteAllText(manifest, ukrainianOnly.Replace("\"ukrainian\":", "\"uk\":"));
    Throws<InputException>(() => TranslationInput.Load(path, null), "Web API language code is rejected");
    File.WriteAllText(manifest, ukrainianOnly.Replace("ukrainian.txt", "missing.txt"));
    Throws<FileNotFoundException>(() => TranslationInput.Load(path, null), "Manifest entry with a missing file");
    File.WriteAllText(manifest, """{"primaryLanguage":"english","languages":{}}""");
    Throws<InputException>(() => TranslationInput.Load(path, null), "Empty manifest");
    File.WriteAllText(manifest, json);

    File.WriteAllText(english, "Different");
    Throws<InputException>(() => TranslationInput.Load(path, null), "Checksum mismatch");
    File.WriteAllBytes(english, englishBytes);
    File.WriteAllText(manifest, json.Replace("\"russian\":", "\"english\":"));
    Throws<InputException>(() => TranslationInput.Load(path, null), "Duplicate language");
    File.WriteAllText(manifest, json.Replace("schinese.txt", "../schinese.txt"));
    Throws<InputException>(() => TranslationInput.Load(path, null), "Description outside source folder");
    File.WriteAllText(manifest, json);
    File.WriteAllBytes(Path.Combine(path, "russian.txt"), [0xC0, 0x80]);
    Throws<DecoderFallbackException>(() => TranslationInput.Load(path, null), "Malformed UTF-8");
    File.WriteAllText(Path.Combine(path, "russian.txt"), new string('я', 4000));
    Throws<InputException>(() => TranslationInput.Load(path, null), "Description UTF-8 byte limit");
    File.WriteAllText(manifest, json.Replace("Synthetic title", new string('ё', 65)));
    Throws<InputException>(() => TranslationInput.Load(path, null), "Title UTF-8 byte limit");

    using var output = new StringWriter();
    var client = new FakeSteam(Id);
    var workshop = new Workshop(client, output);
    Equal(0, workshop.Publish(Id, translations), "Publish and verify success");
    Equal("read:english,submit:english,submit:russian,submit:schinese,read:english,read:russian,read:schinese",
        string.Join(',', client.Operations), "Read and update sequence");
    Equal(translations[2].Description, client.Saved["schinese"].Description, "Submitted text");
    var readEnglish = client.Saved["english"];
    client.Saved["english"] = readEnglish with { Description = readEnglish.Description.Replace("\r\n", "\n") };
    Equal(3, workshop.Verify(Id, [only]), "Modified line endings are a mismatch");
    Equal(true, output.ToString().Contains("форматом переносов CRLF/LF"), "Line-ending diagnostics");
    client.Saved["english"] = readEnglish;

    client.Saved.Remove("russian");
    Equal(3, workshop.Verify(Id, translations), "Absent translation can return English");
    Equal(true, output.ToString().Contains("Steam вернул значение english"), "Fallback diagnostics");
    var sharesEnglishTitle = translations[1] with { Title = translations[0].Title };
    client.Saved["russian"] = sharesEnglishTitle;
    Equal(3, workshop.Verify(Id, [sharesEnglishTitle]), "English-equivalent title is ambiguous even when description matches");

    client.Operations.Clear();
    client.FailLanguage = "russian";
    Equal(4, workshop.Publish(Id, translations), "Partial failure");
    Equal("read:english,submit:english,submit:russian", string.Join(',', client.Operations), "Stops before next language");
    Equal(true, output.ToString().Contains("schinese: отправка не начата"), "Per-language result");

    client.Operations.Clear();
    client.TargetApp = 480;
    Throws<SteamOperationException>(() => workshop.Publish(Id, translations), "Wrong AppID");
    client.TargetApp = Workshop.AppId;
    Throws<SteamOperationException>(() => workshop.Publish(Id + 1, translations), "Wrong PublishedFileId");
    client.Account = 2;
    Throws<SteamOperationException>(() => workshop.Publish(Id, translations), "Wrong owner");
    client.Account = 1;
    client.HasLicense = false;
    Throws<SteamOperationException>(() => workshop.Publish(Id, translations), "Missing license");
    Equal(0, workshop.Inspect(Id, TranslationInput.DefaultInspectionLanguages), "Inspect can read without license gate");
    Equal(true, client.Operations.All(operation => operation.StartsWith("read:")), "No submissions after rejected preflight or during inspect");
    client.Operations.Clear();
    Equal(0, workshop.Inspect(Id, ["ukrainian"]), "Specific new language can be inspected");
    Equal("read:english,read:ukrainian", string.Join(',', client.Operations), "Inspect queries only the selected language and fallback");
    client.Operations.Clear();
    client.HasLicense = true;
    Equal(0, workshop.Publish(Id, additional), "Publish only the supplied translation");
    Equal("read:english,submit:ukrainian,read:english,read:ukrainian",
        string.Join(',', client.Operations), "Missing languages are skipped");
    Console.WriteLine("Passed input validation, workflow, fallback and partial-failure checks (mock Steam).");
}
finally
{
    temp.Delete(recursive: true);
}

static void Equal<T>(T expected, T actual, string example)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{example}: expected {expected}, got {actual}.");
}

static void Throws<T>(Action test, string example) where T : Exception
{
    try
    {
        test();
    }
    catch (T)
    {
        return;
    }
    throw new InvalidOperationException($"{example}: expected {typeof(T).Name}.");
}

internal sealed class FakeSteam(ulong targetId) : IWorkshopClient
{
    public ulong Account { get; set; } = 1;
    public bool HasLicense { get; set; } = true;
    public uint TargetApp { get; set; } = Workshop.AppId;
    public string? FailLanguage { get; set; }
    public List<string> Operations { get; } = [];
    public Dictionary<string, Translation> Saved { get; } =
        new() { ["english"] = new("english", "Old title", "Old description") };

    public WorkshopItem Read(ulong id, string language)
    {
        Operations.Add($"read:{language}");
        var text = Saved.GetValueOrDefault(language, Saved["english"]);
        return new(targetId, TargetApp, 1, text.Title, text.Description);
    }

    public void Submit(ulong id, Translation translation)
    {
        Operations.Add($"submit:{translation.Language}");
        if (id != targetId || translation.Language == FailLanguage)
            throw new SteamOperationException("Simulated failure.");
        Saved[translation.Language] = translation;
    }
}
