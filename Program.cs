using System.Text;
using System.Text.Json;

Console.OutputEncoding = new UTF8Encoding(false);

try
{
    if (args.Length == 0 || args is ["--help"] or ["-h"])
    {
        Console.WriteLine($"""
            SteamWorkshopTranslations / Project Zomboid (108600)
              preview <ID|Workshop URL> <folder> [--title <title>] [--language <code>]
              inspect <ID|Workshop URL> [--language <code>]
              verify  <ID|Workshop URL> <folder> [--title <title>] [--language <code>]
              publish <ID|Workshop URL> <folder> [--title <title>] [--language <code>] --apply
              languages   Коды языков / Language codes

            RU — Начните с preview. Укажите папку с localizations.json
                 или english.txt и --title. Предпросмотр работает без Steam.
                 Войдите в Steam с лицензией Project Zomboid и выполните команду
                 настройки в PowerShell из папки утилиты. В примерах подставьте ID своей работы.
                 При отправке проверьте карточку и введите её ID.

            EN — Start with preview. Supply a folder containing localizations.json
                 or english.txt with --title. Preview works offline.
                 Sign in to Steam with a Project Zomboid license and run the setup
                 command in PowerShell from the app folder. Replace the example ID with your item's ID.
                 To publish, check the item and type its ID.

              {SteamClient.SetupCommand}
              .\SteamWorkshopTranslations.exe inspect "https://steamcommunity.com/sharedfiles/filedetails/?id=123456789"
              .\SteamWorkshopTranslations.exe preview 123456789 ".\translations" --title "Example Mod"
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
    var id = Workshop.ParseItemId(args.Length < 2 ? "" : args[1]);

    if (command == "inspect")
    {
        var requested = args switch
        {
            [_, _] => TranslationInput.DefaultInspectionLanguages,
            [_, _, "--language", var code] => [SteamLanguage(code)],
            _ => throw new InputException("Использование / Usage: inspect <ID|Workshop URL> [--language <code>].")
        };
        using var inspector = new SteamClient();
        return new Workshop(inspector, Console.Out).Inspect(id, requested);
    }

    if (args.Length < 3)
        throw new InputException("Укажите папку с описаниями. / Supply a folder with descriptions.");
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
        throw new InputException("Для отправки укажите --apply. Начните с preview. / Use --apply to publish. Start with preview.");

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
    return command == "verify" ? workshop.Verify(id, translations) : workshop.Publish(id, translations, Console.In);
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
