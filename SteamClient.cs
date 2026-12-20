using System.Diagnostics;
using Steamworks;

internal sealed class SteamClient : IWorkshopClient, IDisposable
{
    internal const string SetupCommand = "Set-Content -LiteralPath steam_appid.txt -Value '108600' -Encoding ascii";
    private static readonly AppId_t App = new(Workshop.AppId);
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SubmitTimeout = TimeSpan.FromMinutes(2);

    public SteamClient()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new SteamOperationException(Ui.Text("Steam access requires Windows x64.", "Для подключения к Steam требуется Windows x64."));
        var result = SteamAPI.InitEx(out var details);
        if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            throw new SteamOperationException(Ui.English ? $"""
                Steam initialization failed ({result}). {details}
                Sign in to Steam and run this in PowerShell from the app folder.
                  {SetupCommand}
                """ : $"""
                Не удалось подключиться к Steam ({result}). {details}
                Войдите в Steam и выполните в PowerShell из папки утилиты.
                  {SetupCommand}
                """);

        try
        {
            var actualApp = SteamUtils.GetAppID();
            if (actualApp != App)
                throw new SteamOperationException(Ui.English
                    ? $"Steam is running with AppID {actualApp}. Expected {App}."
                    : $"Steam запущен в контексте AppID {actualApp}; требуется {App}.");
            if (!SteamUser.BLoggedOn())
                throw new SteamOperationException(Ui.Text("Sign in to the Steam client.", "В клиенте Steam нужен активный вход в аккаунт."));

            Account = SteamUser.GetSteamID().m_SteamID;
            if (Account == 0)
                throw new SteamOperationException(Ui.Text("Steam did not return an account ID.", "Steam не вернул идентификатор аккаунта."));
        }
        catch
        {
            SteamAPI.Shutdown();
            throw;
        }
    }

    public ulong Account { get; }
    public bool HasLicense => SteamApps.BIsSubscribedApp(App);

    public WorkshopItem Read(ulong id, string language)
    {
        PublishedFileId_t[] ids = [new(id)];
        var query = SteamUGC.CreateQueryUGCDetailsRequest(ids, 1);
        if (query == UGCQueryHandle_t.Invalid)
            throw new SteamOperationException(Ui.Text("CreateQueryUGCDetailsRequest returned an invalid query handle.", "CreateQueryUGCDetailsRequest вернул недействительный запрос."));

        try
        {
            Require(SteamUGC.SetLanguage(query, language), "SetLanguage");
            Require(SteamUGC.SetReturnLongDescription(query, true), "SetReturnLongDescription");
            Require(SteamUGC.SetAllowCachedResponse(query, 0), "SetAllowCachedResponse");

            var result = Await<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), "SendQueryUGCRequest", QueryTimeout);
            CheckResult(result.m_eResult, Ui.Text("Steam Workshop query", "Запрос Steam Workshop"));
            if (result.m_handle != query || result.m_unNumResultsReturned != 1 || result.m_bCachedData)
                throw new SteamOperationException(Ui.Text("Expected exactly one fresh result from Steam.", "Steam не вернул ровно одну свежую запись для запроса."));

            Require(SteamUGC.GetQueryUGCResult(query, 0, out var item), "GetQueryUGCResult");
            CheckResult(item.m_eResult, Ui.Text("Steam Workshop item read", "Чтение работы Steam Workshop"));
            return new WorkshopItem(item.m_nPublishedFileId.m_PublishedFileId, item.m_nConsumerAppID.m_AppId,
                item.m_ulSteamIDOwner, item.m_rgchTitle, item.m_rgchDescription);
        }
        finally
        {
            SteamUGC.ReleaseQueryUGCRequest(query);
        }
    }

    public void Submit(ulong id, Translation translation)
    {
        var update = SteamUGC.StartItemUpdate(App, new PublishedFileId_t(id));
        if (update == UGCUpdateHandle_t.Invalid)
            throw new SteamOperationException(Ui.Text("StartItemUpdate rejected the AppID or PublishedFileId.", "StartItemUpdate отклонил AppID или PublishedFileId."));

        Require(SteamUGC.SetItemUpdateLanguage(update, translation.Language), "SetItemUpdateLanguage");
        Require(SteamUGC.SetItemTitle(update, translation.Title), "SetItemTitle");
        Require(SteamUGC.SetItemDescription(update, translation.Description), "SetItemDescription");

        var result = Await<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(update, null), "SubmitItemUpdate", SubmitTimeout);
        if (result.m_bUserNeedsToAcceptWorkshopLegalAgreement)
            throw new SteamOperationException(Ui.English
                ? $"Steam requires acceptance of the Workshop agreement. Result: {result.m_eResult}. Verify the saved text."
                : $"Steam требует принять соглашение Workshop. Ответ: {result.m_eResult}. Состояние текста требует сверки.");
        CheckResult(result.m_eResult, Ui.Text("Steam Workshop update", "Обновление Steam Workshop"));
        if (result.m_nPublishedFileId.m_PublishedFileId != id)
            throw new SteamOperationException(Ui.Text("The update returned an unexpected PublishedFileId. Verify the saved text.", "Ответ на обновление содержит неожиданный PublishedFileId. Состояние текста требует сверки."));
    }

    private static T Await<T>(SteamAPICall_t call, string operation, TimeSpan timeout) where T : struct
    {
        if (call == SteamAPICall_t.Invalid)
            throw new SteamOperationException(Ui.English
                ? $"{operation} returned an invalid call handle."
                : $"{operation} вернул недействительный идентификатор вызова.");

        (T Value, bool IoFailure)? completion = null;
        using var callback = CallResult<T>.Create((value, failure) => completion = (value, failure));
        callback.Set(call);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            SteamAPI.RunCallbacks();
            if (completion is { } result)
            {
                if (result.IoFailure)
                    throw new SteamOperationException(Ui.English
                        ? $"{operation}: Steam communication failed ({SteamUtils.GetAPICallFailureReason(call)}). Outcome unknown."
                        : $"{operation}: ошибка обмена со Steam ({SteamUtils.GetAPICallFailureReason(call)}). Итог вызова неизвестен.");
                return result.Value;
            }

            Thread.Sleep(25);
        }

        throw new SteamOperationException(Ui.English
            ? $"{operation}: Steam did not respond within {timeout.TotalSeconds:0} seconds. Outcome unknown."
            : $"{operation}: Steam не ответил за {timeout.TotalSeconds:0} с. Итог вызова неизвестен.");
    }

    private static void Require(bool success, string operation)
    {
        if (!success)
            throw new SteamOperationException(Ui.English
                ? $"{operation} rejected the parameters."
                : $"{operation} отклонил параметры.");
    }

    private static void CheckResult(EResult result, string operation)
    {
        if (result != EResult.k_EResultOK)
            throw new SteamOperationException($"{operation}: {result} ({(int)result}).");
    }

    public void Dispose() => SteamAPI.Shutdown();
}
