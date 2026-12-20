using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

const ulong Id = 123456789;
const string Body = "[b]Line[/b]\r\n\r\n[sup]测试 — ё[/sup]  \n";

var idText = Id.ToString(CultureInfo.InvariantCulture);
Equal(Id, Workshop.ParseItemId(idText), "Numeric target");
Equal(Id, Workshop.ParseItemId($"https://steamcommunity.com/sharedfiles/filedetails/?searchtext=mod&id={Id}"), "Shared Workshop link");
Equal(Id, Workshop.ParseItemId($"https://steamcommunity.com/workshop/filedetails/?id={Id}#details"), "Workshop link");
foreach (var invalid in new[]
{
    "0", "18446744073709551615",
    $"https://steamcommunity.com.example/sharedfiles/filedetails/?id={Id}",
    $"https://other.example@steamcommunity.com/sharedfiles/filedetails/?id={Id}",
    $"https://steamcommunity.com/sharedfiles/filedetails/?id={Id}&i%64=222333444",
    $"https://steamcommunity.com/app/108600?id={Id}",
    $"https://steamcommunity.com/sharedfiles/filedetails/#?id={Id}"
})
    Throws<InputException>(() => Workshop.ParseItemId(invalid), $"Reject invalid target {invalid}");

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
    foreach (var answer in new string?[] { null, "", "yes", "123456788" })
    {
        client.Operations.Clear();
        using var decline = new ConfirmationReader(() => answer);
        Equal(5, workshop.Publish(Id, translations, decline), "Cancel without exact ID confirmation");
        Equal("read:english", string.Join(',', client.Operations), "Cancellation never submits or verifies");
    }

    client.Operations.Clear();
    output.GetStringBuilder().Clear();
    using var confirm = new ConfirmationReader(() =>
    {
        Equal("read:english", string.Join(',', client.Operations), "The target is read before consent and no language has been submitted");
        Equal(true, output.ToString().Contains($"PublishedFileId {Id}"), "Show target ID before consent");
        Equal(true, output.ToString().Contains("Old title"), "Show live title before consent");
        return idText;
    });
    Equal(0, workshop.Publish(Id, translations, confirm), "Publish and verify success");
    Equal("read:english,submit:english,submit:russian,submit:schinese,read:english,read:russian,read:schinese",
        string.Join(',', client.Operations), "Read and update sequence");
    Equal(true, output.ToString().Contains("Steam accepted 3/3"), "Independent upload result");
    Equal(true, output.ToString().Contains("Verified 3"), "Independent verification result");
    Equal(translations[2].Description, client.Saved["schinese"].Description, "Submitted text");
    var readEnglish = client.Saved["english"];
    client.Saved["english"] = readEnglish with { Description = readEnglish.Description.Replace("\r\n", "\n") };
    Equal(3, workshop.Verify(Id, [only]), "Modified line endings are a mismatch");
    Equal(true, output.ToString().Contains("CRLF/LF line endings"), "Line-ending diagnostics");
    client.Saved["english"] = readEnglish;

    client.Saved.Remove("russian");
    Equal(3, workshop.Verify(Id, translations), "Absent translation can return English");
    Equal(true, output.ToString().Contains("Steam returned English"), "Fallback diagnostics");
    var sharesEnglishTitle = translations[1] with { Title = translations[0].Title };
    client.Saved["russian"] = sharesEnglishTitle;
    Equal(3, workshop.Verify(Id, [sharesEnglishTitle]), "English-equivalent title is ambiguous even when description matches");
    Equal(true, output.ToString().Contains("Possible fallback 1"), "Fallback appears in the verification summary");

    var ambiguous = new FakeSteam(Id);
    using var ambiguousOutput = new StringWriter();
    using var accept = new ConfirmationReader(() => idText);
    Equal(3, new Workshop(ambiguous, ambiguousOutput).Publish(Id, [only, sharesEnglishTitle], accept),
        "Fallback ambiguity has a separate verification exit code after a successful upload");
    var resultText = ambiguousOutput.ToString();
    var uploadSummaryIndex = resultText.IndexOf("Steam accepted 2/2", StringComparison.Ordinal);
    var verificationSummaryIndex = resultText.IndexOf("Possible fallback 1", StringComparison.Ordinal);
    Equal(true, uploadSummaryIndex >= 0 && verificationSummaryIndex > uploadSummaryIndex,
        "Successful upload is reported before fallback ambiguity");

    var unavailable = new FakeSteam(Id) { FailReadingAfterSubmit = "english" };
    using var failedReadOutput = new StringWriter();
    Equal(4, new Workshop(unavailable, failedReadOutput).Publish(Id, [only], accept), "Verification can fail after successful upload");
    Equal(true, failedReadOutput.ToString().Contains("Steam accepted 1/1"), "Preserve successful upload result on read error");
    Equal(true, failedReadOutput.ToString().Contains("English read failed"), "Report verification failure separately");

    client.Operations.Clear();
    client.FailLanguage = "russian";
    Equal(4, workshop.Publish(Id, translations, accept), "Partial failure");
    Equal("read:english,submit:english,submit:russian", string.Join(',', client.Operations), "Stops before next language");
    Equal(true, output.ToString().Contains("schinese: upload not started"), "Per-language result");
    Equal(true, output.ToString().Contains("Steam accepted 1/3"), "Partial upload summary");

    client.Operations.Clear();
    client.TargetApp = 480;
    using var unexpectedPrompt = new ConfirmationReader(() => throw new InvalidOperationException("Rejected targets must not ask for confirmation."));
    Throws<SteamOperationException>(() => workshop.Publish(Id, translations, unexpectedPrompt), "Wrong AppID");
    client.TargetApp = Workshop.AppId;
    Throws<SteamOperationException>(() => workshop.Publish(Id + 1, translations, unexpectedPrompt), "Wrong PublishedFileId");
    client.Account = 2;
    Throws<SteamOperationException>(() => workshop.Publish(Id, translations, unexpectedPrompt), "Wrong owner");
    client.Account = 1;
    client.HasLicense = false;
    Throws<SteamOperationException>(() => workshop.Publish(Id, translations, unexpectedPrompt), "Missing license");
    Equal(0, workshop.Inspect(Id, TranslationInput.DefaultInspectionLanguages), "Inspect can read without license gate");
    Equal(true, client.Operations.All(operation => operation.StartsWith("read:")), "No submissions after rejected preflight or during inspect");
    client.Operations.Clear();
    Equal(0, workshop.Inspect(Id, ["ukrainian"]), "Specific new language can be inspected");
    Equal("read:english,read:ukrainian", string.Join(',', client.Operations), "Inspect queries only the selected language and fallback");
    client.Operations.Clear();
    client.HasLicense = true;
    Equal(0, workshop.Publish(Id, additional, accept), "Publish only the supplied translation");
    Equal("read:english,submit:ukrainian,read:english,read:ukrainian",
        string.Join(',', client.Operations), "Missing languages are skipped");
    Equal(true, Ui.English, "Default interface is English");
    Equal(true, output.ToString().Contains("Press Enter to cancel."), "English confirmation");
    Equal(false, output.ToString().Contains("Проверьте"), "No Russian prompt in English");
    Equal(true, client.Saved.ContainsKey("ukrainian"), "Workshop code preserved");
    Throws<InputException>(() => Ui.Configure(["--ui-language"]), "Missing UI language");
    Throws<InputException>(() => Ui.Configure(["--ui-language", "russian"]), "Steam code is not a UI code");
    Throws<InputException>(() => Ui.Configure(["--ui-language", "en", "--ui-language", "ru"]), "Duplicate UI option");
    Equal("preview,1,dir,--title,--ui-language",
        string.Join(',', Ui.Configure(["preview", "1", "dir", "--title", "--ui-language"])), "Preserve title value");
    Equal("verify,1,dir,--language,english",
        string.Join(',', Ui.Configure(["verify", "1", "dir", "--language", "english", "--ui-language", "ru"])),
        "UI selection leaves Workshop language unchanged");
    using var ruOutput = new StringWriter();
    var ruClient = new FakeSteam(Id);
    var ruWorkshop = new Workshop(ruClient, ruOutput);
    Equal(5, ruWorkshop.Publish(Id, translations, new StringReader("")), "Russian cancellation");
    Equal(1, ruClient.Operations.Count, "Cancel before submitting");
    Equal(0, ruWorkshop.Publish(Id, translations, accept), "Russian interface mock publish");
    Equal(translations[1], ruClient.Saved["russian"], "Unmodified localized data");
    var ru = ruOutput.ToString();
    Equal(true, ru.Contains("Проверьте название") && ru.Contains("Отправка отменена."), "Russian confirmation");
    Equal(true, ru.Contains("Steam подтвердил 3/3") && ru.Contains("Совпали 3"), "Russian summaries");
    Equal(false, ru.Contains("Press Enter"), "No English prompt in Russian");
    Equal("--help", Ui.Configure(["--ui-language", "en", "--help"]).Single(), "Help with explicit English");
    Equal(true, Ui.English, "English interface restored");
    Console.WriteLine("Passed input validation, Workshop links, confirmation, fallback and partial-failure checks (mock Steam).");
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
    public string? FailReadingAfterSubmit { get; set; }
    public List<string> Operations { get; } = [];
    public Dictionary<string, Translation> Saved { get; } =
        new() { ["english"] = new("english", "Old title", "Old description") };

    public WorkshopItem Read(ulong id, string language)
    {
        Operations.Add($"read:{language}");
        if (language == FailReadingAfterSubmit && Operations.Any(operation => operation.StartsWith("submit:", StringComparison.Ordinal)))
            throw new SteamOperationException("Simulated verification failure.");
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

internal sealed class ConfirmationReader(Func<string?> readLine) : TextReader
{
    public override string? ReadLine() => readLine();
}
