internal sealed record WorkshopItem(ulong Id, uint AppId, ulong Owner, string Title, string Description);

internal interface IWorkshopClient
{
    ulong Account { get; }
    bool HasLicense { get; }
    WorkshopItem Read(ulong id, string language);
    void Submit(ulong id, Translation translation);
}

internal sealed class SteamOperationException(string message) : Exception(message);

internal sealed class Workshop(IWorkshopClient client, TextWriter output)
{
    public const uint AppId = 108600;

    public int Inspect(ulong id, IReadOnlyList<string> languages)
    {
        var english = CheckTarget(id);
        var failed = false;
        foreach (var language in languages.Where(language => language != "english"))
        {
            try
            {
                var item = ReadTarget(id, language, english.Owner);
                var title = FallbackStatus(item.Title, english.Title);
                var description = FallbackStatus(item.Description, english.Description);
                output.WriteLine($"{language}: название — {title}, описание — {description}.");
            }
            catch (SteamOperationException e)
            {
                output.WriteLine($"{language}: ошибка чтения — {e.Message}");
                failed = true;
            }
        }
        return failed ? 4 : 0;
    }

    public int Verify(ulong id, IReadOnlyList<Translation> translations) =>
        Verify(id, translations, CheckTarget(id));

    public int Publish(ulong id, IReadOnlyList<Translation> translations)
    {
        var target = CheckTarget(id);
        if (target.Owner != client.Account)
            throw new SteamOperationException("Публикация требует входа в Steam под владельцем работы.");
        if (!client.HasLicense)
            throw new SteamOperationException("Steam не подтвердил лицензию для AppID 108600.");

        for (var index = 0; index < translations.Count; index++)
        {
            var translation = translations[index];
            try
            {
                client.Submit(id, translation);
                output.WriteLine($"{translation.Language}: Steam подтвердил обновление.");
            }
            catch (SteamOperationException e)
            {
                output.WriteLine($"{translation.Language}: {e.Message}");
                foreach (var remaining in translations.Skip(index + 1))
                    output.WriteLine($"{remaining.Language}: отправка не начата.");
                output.WriteLine("Сверьте фактический текст командой verify перед повторной отправкой.");
                return 4;
            }
        }

        output.WriteLine("Сверка текста по данным Steam");
        return Verify(id, translations, ReadTarget(id, "english", target.Owner));
    }

    private int Verify(ulong id, IReadOnlyList<Translation> translations, WorkshopItem english)
    {
        var status = 0;
        foreach (var expected in translations)
        {
            try
            {
                var item = expected.Language == "english" ? english : ReadTarget(id, expected.Language, english.Owner);
                var localized = expected.Language != "english";
                var title = Compare(expected.Title, item.Title, localized ? english.Title : null);
                var description = Compare(expected.Description, item.Description, localized ? english.Description : null);
                output.WriteLine($"{expected.Language}: название — {title}, описание — {description}.");
                if (title != "совпало" || description != "совпало")
                    status = Math.Max(status, 3);
            }
            catch (SteamOperationException e)
            {
                output.WriteLine($"{expected.Language}: ошибка чтения — {e.Message}");
                status = 4;
            }
        }
        return status;
    }

    private WorkshopItem CheckTarget(ulong id)
    {
        var item = ReadTarget(id, "english");
        var ownership = item.Owner == client.Account ? "аккаунт Steam владеет работой" : "владелец — другой аккаунт Steam";
        output.WriteLine($"Steam Workshop / AppID {AppId} / PublishedFileId {id}");
        output.WriteLine($"Текущее название (english): {item.Title}");
        output.WriteLine($"Проверка владельца: {ownership}.");
        return item;
    }

    private WorkshopItem ReadTarget(ulong id, string language, ulong? owner = null)
    {
        var item = client.Read(id, language);
        if (item.Id != id || item.AppId != AppId || item.Owner == 0 ||
            (owner is not null && item.Owner != owner))
            throw new SteamOperationException($"Steam вернул другую работу, другой AppID или неожиданный идентификатор владельца для {language}.");
        return item;
    }

    private static string Compare(string expected, string actual, string? english)
    {
        if (expected == actual)
            return actual == english ? "совпадает с english, отдельный перевод не подтверждён" : "совпало";
        if (actual == english)
            return "отличается от файла, Steam вернул значение english";
        if (expected.Replace("\r\n", "\n") == actual.Replace("\r\n", "\n"))
            return "отличается от файла форматом переносов CRLF/LF";
        return "отличается от файла";
    }

    private static string FallbackStatus(string text, string english) =>
        text == english ? "совпадает с english, возможна подстановка" : "отличается от english";
}
