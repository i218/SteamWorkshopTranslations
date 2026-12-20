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

        throw new InputException(Ui.Text("Enter a numeric PublishedFileId or a Steam Workshop URL.", "Укажите числовой PublishedFileId или ссылку Steam Workshop."));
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
                output.WriteLine(Ui.English
                    ? $"{language}: title — {title}, description — {description}."
                    : $"{language}: название — {title}, описание — {description}.");
            }
            catch (SteamOperationException e)
            {
                output.WriteLine(Ui.English
                    ? $"{language}: read failed — {e.Message}"
                    : $"{language}: ошибка чтения — {e.Message}");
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
            throw new SteamOperationException(Ui.Text("Sign in as the Workshop item owner to publish.", "Публикация требует входа в Steam под владельцем работы."));
        if (!client.HasLicense)
            throw new SteamOperationException(Ui.Text("Steam could not confirm a license for AppID 108600.", "Steam не подтвердил лицензию для AppID 108600."));

        var label = Ui.Text("Languages", "Языки");
        output.WriteLine($"{label} — {string.Join(", ", translations.Select(translation => translation.Language))}");
        if (!Ui.English)
            output.WriteLine("Проверьте название выше и введите PublishedFileId этой карточки. Enter отменяет отправку.");
        else
            output.WriteLine("Check the title above and type this item's PublishedFileId. Press Enter to cancel.");
        output.Write("PublishedFileId > ");
        output.Flush();
        var answer = confirmation.ReadLine();
        if (answer?.Trim() != target.Id.ToString(CultureInfo.InvariantCulture))
        {
            output.WriteLine(Ui.Text("Upload canceled.", "Отправка отменена."));
            return 5;
        }

        for (var index = 0; index < translations.Count; index++)
        {
            var translation = translations[index];
            try
            {
                client.Submit(id, translation);
                output.WriteLine(Ui.English
                    ? $"{translation.Language}: Steam accepted the update."
                    : $"{translation.Language}: Steam подтвердил обновление.");
            }
            catch (SteamOperationException e)
            {
                output.WriteLine($"{translation.Language}: {e.Message}");
                foreach (var remaining in translations.Skip(index + 1))
                    output.WriteLine(Ui.English
                        ? $"{remaining.Language}: upload not started."
                        : $"{remaining.Language}: отправка не начата.");
                UploadSummary(index, translations.Count);
                if (!Ui.English)
                    output.WriteLine("Сверьте фактический текст командой verify перед повторной отправкой.");
                else
                    output.WriteLine("Run verify to check the saved text before retrying.");
                return 4;
            }
        }

        UploadSummary(translations.Count, translations.Count);
        return Verify(id, translations, target.Owner);
    }

    private void UploadSummary(int confirmed, int total) =>
        output.WriteLine(Ui.English
            ? $"Upload summary — Steam accepted {confirmed}/{total}."
            : $"Итог отправки — Steam подтвердил {confirmed}/{total}.");

    private int Verify(ulong id, IReadOnlyList<Translation> translations, ulong? owner)
    {
        WorkshopItem english;
        try
        {
            english = owner is null ? CheckTarget(id) : ReadTarget(id, "english", owner);
        }
        catch (SteamOperationException e)
        {
            output.WriteLine(Ui.English
                ? $"Verification summary — English read failed. {e.Message}"
                : $"Итог сверки — ошибка чтения английской версии. {e.Message}");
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
                output.WriteLine(Ui.English
                    ? $"{expected.Language}: title — {title.Text}, description — {description.Text}."
                    : $"{expected.Language}: название — {title.Text}, описание — {description.Text}.");
                outcomes.Add((VerificationStatus)Math.Max((int)title.Status, (int)description.Status));
            }
            catch (SteamOperationException e)
            {
                output.WriteLine(Ui.English
                    ? $"{expected.Language}: read failed — {e.Message}"
                    : $"{expected.Language}: ошибка чтения — {e.Message}");
                outcomes.Add(VerificationStatus.ReadError);
            }
        }

        var verified = outcomes.Count(outcome => outcome == VerificationStatus.Match);
        var ambiguous = outcomes.Count(outcome => outcome == VerificationStatus.Ambiguous);
        var different = outcomes.Count(outcome => outcome == VerificationStatus.Different);
        var readErrors = outcomes.Count(outcome => outcome == VerificationStatus.ReadError);
        output.WriteLine(Ui.English
            ? $"Verification summary — languages {translations.Count}."
            : $"Итог сверки — языков {translations.Count}.");
        output.WriteLine(Ui.English
            ? $"Verified {verified} · Possible fallback {ambiguous} · Mismatches {different} · Read errors {readErrors}."
            : $"Совпали {verified} · Возможна подстановка {ambiguous} · Расхождения {different} · Ошибки чтения {readErrors}.");
        if (readErrors > 0)
            return 4;
        return verified == translations.Count ? 0 : 3;
    }

    private WorkshopItem CheckTarget(ulong id)
    {
        var item = ReadTarget(id, "english");
        var ownership = item.Owner == client.Account
            ? Ui.Text("the signed-in Steam account owns this item", "аккаунт Steam владеет работой")
            : Ui.Text("another Steam account owns this item", "владелец — другой аккаунт Steam");
        output.WriteLine($"Steam Workshop / AppID {AppId} / PublishedFileId {id}");
        output.WriteLine(Ui.English
            ? $"Current title (English): {item.Title}"
            : $"Текущее название (английский): {item.Title}");
        output.WriteLine(Ui.English
            ? $"Ownership check: {ownership}."
            : $"Проверка владельца: {ownership}.");
        return item;
    }

    private WorkshopItem ReadTarget(ulong id, string language, ulong? owner = null)
    {
        var item = client.Read(id, language);
        if (item.Id != id || item.AppId != AppId || item.Owner == 0 ||
            (owner is not null && item.Owner != owner))
            throw new SteamOperationException(Ui.English
                ? $"Steam returned an unexpected item, AppID or owner for {language}."
                : $"Steam вернул другую работу, другой AppID или неожиданный идентификатор владельца для {language}.");
        return item;
    }

    private enum VerificationStatus { Match, Ambiguous, Different, ReadError }

    private static (VerificationStatus Status, string Text) Compare(string expected, string actual, string? english)
    {
        if (expected == actual)
            return actual == english
                ? (VerificationStatus.Ambiguous, Ui.Text("matches English, separate translation unconfirmed", "совпадает с english, отдельный перевод не подтверждён"))
                : (VerificationStatus.Match, Ui.Text("matched", "совпало"));
        if (actual == english)
            return (VerificationStatus.Different, Ui.Text("differs from file, Steam returned English", "отличается от файла, Steam вернул значение english"));
        if (expected.Replace("\r\n", "\n") == actual.Replace("\r\n", "\n"))
            return (VerificationStatus.Different, Ui.Text("differs from file only in CRLF/LF line endings", "отличается от файла форматом переносов CRLF/LF"));
        return (VerificationStatus.Different, Ui.Text("differs from file", "отличается от файла"));
    }

    private static string FallbackStatus(string text, string english) =>
        text == english
            ? Ui.Text("matches English, possible fallback", "совпадает с english, возможна подстановка")
            : Ui.Text("differs from English", "отличается от english");
}
