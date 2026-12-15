using System.Globalization;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = new UTF8Encoding(false);

try
{
    if (args.Length == 0 || args is ["--help"] or ["-h"])
    {
        Console.WriteLine("""
            SteamWorkshopTranslations / Project Zomboid (108600)
              preview <PublishedFileId> <папка> [--title <название>] [--language <код>]
              inspect <PublishedFileId> [--language <код>]
              verify  <PublishedFileId> <папка> [--title <название>] [--language <код>]
              publish <PublishedFileId> <папка> [--title <название>] [--language <код>] --apply
              languages

            Команда languages выводит поддерживаемые коды Steamworks. Для чтения Steam запустите клиент Steam и войдите в аккаунт.
            """);
        return 0;
    }

    var command = args[0];
    if (args is ["languages"])
    {
        Console.WriteLine(string.Join(Environment.NewLine, TranslationInput.Languages));
        return 0;
    }

    if (command is not ("preview" or "inspect" or "verify" or "publish"))
        throw new InputException($"Неизвестная команда «{command}». См. --help.");
    if (args.Length < 2 || !ulong.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
        id is 0 or ulong.MaxValue)
        throw new InputException("Укажите действительный ненулевой PublishedFileId в десятичном виде.");

    if (command == "inspect")
    {
        var requested = args switch
        {
            [_, _] => TranslationInput.DefaultInspectionLanguages,
            [_, _, "--language", var code] => [SteamLanguage(code)],
            _ => throw new InputException("Команда inspect принимает PublishedFileId и необязательный --language.")
        };
        using var inspector = new SteamClient();
        return new Workshop(inspector, Console.Out).Inspect(id, requested);
    }

    if (args.Length < 3)
        throw new InputException("Укажите папку с описаниями.");
    string? title = null;
    string? language = null;
    var apply = false;
    for (var i = 3; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--title" when i + 1 < args.Length && title is null:
                title = args[++i];
                break;
            case "--language" when i + 1 < args.Length && language is null:
                language = SteamLanguage(args[++i]);
                break;
            case "--apply" when command == "publish" && !apply:
                apply = true;
                break;
            default:
                throw new InputException($"Неверный или повторный параметр «{args[i]}». См. --help.");
        }
    }

    if (command == "publish" && !apply)
        throw new InputException("Для отправки в Steam требуется явный параметр --apply. Предпросмотр выполняется командой preview.");

    var translations = TranslationInput.Load(args[2], title);
    if (language is not null)
    {
        translations = translations.Where(translation => translation.Language == language).ToArray();
        if (translations.Count == 0)
            throw new InputException($"В папке нет перевода «{language}».");
    }

    if (command == "preview")
    {
        Console.WriteLine($"Предпросмотр / AppID {Workshop.AppId} / PublishedFileId {id}");
        foreach (var translation in translations)
        {
            Console.WriteLine($"\n[{translation.Language}] {translation.Title}");
            Console.WriteLine($"Описание ({TranslationInput.Utf8.GetByteCount(translation.Description)} байт UTF-8)");
            Console.Write(translation.Description);
            Console.WriteLine();
        }

        Console.WriteLine($"\nВыбрано языков: {translations.Count}.");
        return 0;
    }

    using var steam = new SteamClient();
    var workshop = new Workshop(steam, Console.Out);
    return command == "verify" ? workshop.Verify(id, translations) : workshop.Publish(id, translations);
}
catch (Exception e) when (e is InputException or IOException or UnauthorizedAccessException or JsonException
    or DecoderFallbackException or EncoderFallbackException or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine($"Входные данные: {e.Message}");
    return 2;
}
catch (Exception e) when (e is SteamOperationException or DllNotFoundException or EntryPointNotFoundException
    or BadImageFormatException or TypeInitializationException)
{
    Console.Error.WriteLine($"Steamworks: {e.Message}");
    return 4;
}

static string SteamLanguage(string code) =>
    TranslationInput.Languages.Contains(code)
        ? code
        : throw new InputException($"Неизвестный код языка Steamworks «{code}». См. languages.");
