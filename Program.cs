using System.Globalization;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = new UTF8Encoding(false);

try
{
    args = Ui.Configure(args);
    if (args.Length == 0 || args is ["--help"] or ["-h"])
    {
        Console.WriteLine(Ui.English ? $"""
            SteamWorkshopTranslations / Project Zomboid (108600)
            Usage: SteamWorkshopTranslations.exe [--ui-language en|ru] <command>

              preview <ID|Workshop URL> <folder> [--title <title>] [--language <code>]
              inspect <ID|Workshop URL> [--language <code>]
              verify  <ID|Workshop URL> <folder> [--title <title>] [--language <code>]
              publish <ID|Workshop URL> <folder> [--title <title>] [--language <code>] --apply
              languages   List Steamworks language codes

            --ui-language ru   Switch to Russian. English is the default.
            --language <code>  Select a Workshop translation, for example russian.

            Start with preview. Supply localizations.json or english.txt with --title.
            Preview works offline. For Steam access, sign in with a Project Zomboid license
            and run the setup command in PowerShell from the app folder.
            Replace the example ID with your item's ID. To publish, confirm the ID when prompted.
            Use verify to compare saved titles and descriptions with your files.

              {SteamClient.SetupCommand}
              .\SteamWorkshopTranslations.exe inspect 123456789
              .\SteamWorkshopTranslations.exe verify 123456789 ".\translations"
            """ : $"""
            SteamWorkshopTranslations / Project Zomboid (108600)
            Запуск: SteamWorkshopTranslations.exe [--ui-language en|ru] <команда>

              preview <ID|ссылка> <папка> [--title <название>] [--language <код>]
              inspect <ID|ссылка> [--language <код>]
              verify  <ID|ссылка> <папка> [--title <название>] [--language <код>]
              publish <ID|ссылка> <папка> [--title <название>] [--language <код>] --apply
              languages   Список кодов языков Steamworks

            --ui-language ru   Русский интерфейс. По умолчанию используется английский.
            --language <код>   Выбор перевода Workshop, например russian.

            Начните с preview. Подготовьте localizations.json или english.txt с параметром --title.
            Предпросмотр работает без Steam. Для доступа к Steam войдите с лицензией Project Zomboid
            и выполните команду настройки в PowerShell из папки утилиты.
            Подставьте ID своей работы. Для отправки подтвердите ID по запросу программы.
            Команда verify сверит сохранённые названия и описания с вашими файлами.

              {SteamClient.SetupCommand}
              .\SteamWorkshopTranslations.exe --ui-language ru inspect 123456789
              .\SteamWorkshopTranslations.exe --ui-language ru verify 123456789 ".\translations"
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
        throw new InputException(Ui.English
            ? $"Unknown command '{command}'. See --help."
            : $"Неизвестная команда «{command}». См. --help.");
    var id = Workshop.ParseItemId(args.Length < 2 ? "" : args[1]);

    if (command == "inspect")
    {
        var requested = args switch
        {
            [_, _] => TranslationInput.DefaultInspectionLanguages,
            [_, _, "--language", var code] => [SteamLanguage(code)],
            _ => throw new InputException(Ui.Text("Usage: inspect <ID|Workshop URL> [--language <code>].", "Использование: inspect <ID|ссылка> [--language <код>]."))
        };
        using var inspector = new SteamClient();
        return new Workshop(inspector, Console.Out).Inspect(id, requested);
    }

    if (args.Length < 3)
        throw new InputException(Ui.Text("Supply a folder with descriptions.", "Укажите папку с описаниями."));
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
                throw new InputException(Ui.English
                    ? $"Invalid or duplicate option '{args[i]}'. See --help."
                    : $"Неверный или повторный параметр «{args[i]}». См. --help.");
        }
    }

    if (command == "publish" && !apply)
        throw new InputException(Ui.Text("Use --apply to publish. Start with preview.", "Для отправки укажите --apply. Начните с preview."));

    var translations = TranslationInput.Load(args[2], title);
    if (language is not null)
    {
        translations = translations.Where(translation => translation.Language == language).ToArray();
        if (translations.Count == 0)
            throw new InputException(Ui.English
                ? $"No translation for '{language}' in this folder."
                : $"В папке нет перевода «{language}».");
    }

    if (command == "preview")
    {
        Console.WriteLine(Ui.English
            ? $"Preview / AppID {Workshop.AppId} / PublishedFileId {id}"
            : $"Предпросмотр / AppID {Workshop.AppId} / PublishedFileId {id}");
        foreach (var translation in translations)
        {
            Console.WriteLine($"\n[{translation.Language}] {translation.Title}");
            Console.WriteLine(Ui.English
                ? $"Description ({TranslationInput.Utf8.GetByteCount(translation.Description)} UTF-8 bytes)"
                : $"Описание ({TranslationInput.Utf8.GetByteCount(translation.Description)} байт UTF-8)");
            Console.Write(translation.Description);
            Console.WriteLine();
        }

        Console.WriteLine(Ui.English
            ? $"\nSelected languages: {translations.Count}."
            : $"\nВыбрано языков: {translations.Count}.");
        return 0;
    }

    using var steam = new SteamClient();
    var workshop = new Workshop(steam, Console.Out);
    return command == "verify" ? workshop.Verify(id, translations) : workshop.Publish(id, translations, Console.In);
}
catch (Exception e) when (e is InputException or IOException or UnauthorizedAccessException or JsonException
    or DecoderFallbackException or EncoderFallbackException or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine(Ui.English
        ? $"Input error: {e.Message}"
        : $"Входные данные: {e.Message}");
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
        : throw new InputException(Ui.English
            ? $"Unknown Steamworks language code '{code}'. See languages."
            : $"Неизвестный код языка Steamworks «{code}». См. languages.");

internal static class Ui
{
    public static bool English { get; private set; } = true;

    public static string Text(string english, string russian) => English ? english : russian;

    public static string[] Configure(string[] args)
    {
        English = true;
        var specified = false;
        // Leave positional arguments and values such as --title "--ui-language" intact.
        var remaining = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] != "--ui-language")
            {
                remaining.Add(args[i]);
                if ((args[i] is "--title" or "--language") && i + 1 < args.Length)
                    remaining.Add(args[++i]);
                continue;
            }

            if (specified || i + 1 >= args.Length || args[i + 1] is not ("en" or "ru"))
                throw new InputException(Text("Use --ui-language en or --ui-language ru once.",
                    "Укажите --ui-language en или --ui-language ru один раз."));
            specified = true;
            English = args[++i] == "en";
        }

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(English ? "en" : "ru");
        return remaining.ToArray();
    }
}
