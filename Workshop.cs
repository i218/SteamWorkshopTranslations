using System.Globalization;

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

    public static ulong ParseItemId(string value)
    {
        if (TryItemId(value.Trim(), out var id))
            return id;

        if (Uri.TryCreate(value, UriKind.Absolute, out var url) &&
            url.Scheme is "https" or "http" &&
            url.IdnHost is "steamcommunity.com" or "www.steamcommunity.com" &&
            url.IsDefaultPort && url.UserInfo.Length == 0 &&
            url.AbsolutePath.TrimEnd('/') is "/sharedfiles/filedetails" or "/workshop/filedetails")
        {
            var ids = url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split('=', 2))
                .Where(part => Uri.UnescapeDataString(part[0]).Equals("id", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (ids is [[_, var token]] && TryItemId(Uri.UnescapeDataString(token), out id))
                return id;
        }

        throw new InputException("Укажите числовой PublishedFileId или ссылку Steam Workshop. / Enter a numeric PublishedFileId or a Steam Workshop URL.");
    }

    private static bool TryItemId(string value, out ulong id) =>
        ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) &&
        id is not (0 or ulong.MaxValue);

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
        Verify(id, translations, owner: null);

    public int Publish(ulong id, IReadOnlyList<Translation> translations, TextReader confirmation)
    {
        var target = CheckTarget(id);
        if (target.Owner != client.Account)
            throw new SteamOperationException("Публикация требует входа в Steam под владельцем работы.");
        if (!client.HasLicense)
            throw new SteamOperationException("Steam не подтвердил лицензию для AppID 108600.");

        output.WriteLine($"Языки / Languages — {string.Join(", ", translations.Select(translation => translation.Language))}");
        output.WriteLine("Проверьте название выше и введите PublishedFileId этой карточки. Enter отменяет отправку.");
        output.WriteLine("Check the title above and type this item's PublishedFileId. Press Enter to cancel.");
        output.Write("PublishedFileId > ");
        output.Flush();
        var answer = confirmation.ReadLine();
        if (answer?.Trim() != target.Id.ToString(CultureInfo.InvariantCulture))
        {
            output.WriteLine("Отправка отменена. / Upload canceled.");
            return 5;
        }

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
                UploadSummary(index, translations.Count);
                output.WriteLine("Сверьте фактический текст командой verify перед повторной отправкой.");
                output.WriteLine("Run verify to check the saved text before retrying.");
                return 4;
            }
        }

        UploadSummary(translations.Count, translations.Count);
        return Verify(id, translations, target.Owner);
    }

    private void UploadSummary(int confirmed, int total) =>
        output.WriteLine($"Итог отправки / Upload summary — Steam подтвердил / accepted {confirmed}/{total}.");

    private int Verify(ulong id, IReadOnlyList<Translation> translations, ulong? owner)
    {
        WorkshopItem english;
        try
        {
            english = owner is null ? CheckTarget(id) : ReadTarget(id, "english", owner);
        }
        catch (SteamOperationException e)
        {
            output.WriteLine($"Итог сверки / Verification summary — ошибка чтения английской версии / English read failed. {e.Message}");
            return 4;
        }

        var outcomes = new List<VerificationStatus>(translations.Count);
        foreach (var expected in translations)
        {
            try
            {
                var item = expected.Language == "english" ? english : ReadTarget(id, expected.Language, english.Owner);
                var localized = expected.Language != "english";
                var title = Compare(expected.Title, item.Title, localized ? english.Title : null);
                var description = Compare(expected.Description, item.Description, localized ? english.Description : null);
                output.WriteLine($"{expected.Language}: название — {title.Text}, описание — {description.Text}.");
                outcomes.Add((VerificationStatus)Math.Max((int)title.Status, (int)description.Status));
            }
            catch (SteamOperationException e)
            {
                output.WriteLine($"{expected.Language}: ошибка чтения — {e.Message}");
                outcomes.Add(VerificationStatus.ReadError);
            }
        }

        var verified = outcomes.Count(outcome => outcome == VerificationStatus.Match);
        var ambiguous = outcomes.Count(outcome => outcome == VerificationStatus.Ambiguous);
        var different = outcomes.Count(outcome => outcome == VerificationStatus.Different);
        var readErrors = outcomes.Count(outcome => outcome == VerificationStatus.ReadError);
        output.WriteLine($"Итог сверки / Verification summary — языки / languages {translations.Count}.");
        output.WriteLine($"Совпали / Verified {verified} · Возможен fallback / Possible fallback {ambiguous} · Расхождения / Mismatches {different} · Ошибки чтения / Read errors {readErrors}.");
        if (readErrors > 0)
            return 4;
        return verified == translations.Count ? 0 : 3;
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

    private enum VerificationStatus { Match, Ambiguous, Different, ReadError }

    private static (VerificationStatus Status, string Text) Compare(string expected, string actual, string? english)
    {
        if (expected == actual)
            return actual == english
                ? (VerificationStatus.Ambiguous, "совпадает с english, отдельный перевод не подтверждён")
                : (VerificationStatus.Match, "совпало");
        if (actual == english)
            return (VerificationStatus.Different, "отличается от файла, Steam вернул значение english");
        if (expected.Replace("\r\n", "\n") == actual.Replace("\r\n", "\n"))
            return (VerificationStatus.Different, "отличается от файла форматом переносов CRLF/LF");
        return (VerificationStatus.Different, "отличается от файла");
    }

    private static string FallbackStatus(string text, string english) =>
        text == english ? "совпадает с english, возможна подстановка" : "отличается от english";
}
