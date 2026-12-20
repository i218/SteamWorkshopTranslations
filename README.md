# SteamWorkshopTranslations

[Русская версия](README.ru.md)

Windows x64 command-line tool for updating localized titles and descriptions of existing Project Zomboid Steam Workshop items (AppID `108600`). Pass a Workshop URL or numeric `PublishedFileId`. The CLI updates one language at a time, starting with `english`, `russian` and `schinese` when present. It leaves item files, visibility, tags and preview images untouched.

**Interface language.** Builds from `main` default to English. Place `--ui-language ru` before the command for Russian or use `--ui-language en` for explicit English. `--language` selects the Workshop translation independently. For example, `./SteamWorkshopTranslations.exe inspect 3824474925 --language russian` checks the Russian translation with English messages.

The [v1.0.1 release](https://github.com/i218/SteamWorkshopTranslations/releases/tag/v1.0.1) predates the language switch. [Build from source](#build-from-source) for the interface shown below.

## Screenshots

![Project Aces Core ownership check and verification across three languages](docs/images/inspect-and-verify.png)

`inspect` and `verify` read Project Aces Core from Steam without submitting changes. All three descriptions matched. The Russian title is identical to the English title, so Steam may have returned the English fallback.

![Built-in help with Steam setup and command examples](docs/images/cli-help.png)

## First run

Download the Windows x64 ZIP from the [latest release](https://github.com/i218/SteamWorkshopTranslations/releases/latest) and extract it. The ZIP includes the .NET runtime. Open PowerShell in the app folder and start with a preview.

```powershell
./SteamWorkshopTranslations.exe --help
$item = Read-Host 'Steam Workshop URL or PublishedFileId'
$translations = Read-Host 'Translation folder'
./SteamWorkshopTranslations.exe preview $item $translations
```

For a folder containing only `english.txt`, add `--title 'Example Mod'`. For multiple languages, use the [sample manifest](#input-files). Preview works offline.

## Steam setup

Sign in to desktop Steam with a Project Zomboid license. Create the local context file in the app folder and run the commands from there. Publishing requires the item's owner account. [Steamworks API initialization](https://partner.steamgames.com/doc/sdk/api#initialization)

```powershell
Set-Content -LiteralPath steam_appid.txt -Value '108600' -Encoding ascii
./SteamWorkshopTranslations.exe inspect $item
./SteamWorkshopTranslations.exe verify $item $translations
```

## Build from source

Use the .NET 10 SDK for Windows x64. Preview works immediately after the build.

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
Set-Location ./bin/Release/net10.0
./SteamWorkshopTranslations.exe --help
```

For `inspect`, `verify` and `publish`, put a compatible 64-bit `steam_api64.dll` beside the EXE and follow the Steam setup above. Steamworks.NET 2024.8.0 requires the `SteamAPI_SteamUGC_v020` export. Use the [matching Standalone release](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2024.8.0). The DLL installed with the game may expose different interfaces.

## Input files

Create `localizations.json` in the translation folder. Provide at least one entry in `languages`. Omitted languages are skipped. Each listed file must be present in the same folder. Keep `primaryLanguage` set to `english` for the fallback comparison. An optional `sha256` per language covers the original file bytes, including any BOM and line endings.

```json
{
  "primaryLanguage": "english",
  "languages": {
    "english": { "title": "Example Mod", "descriptionFile": "english.txt" },
    "russian": { "title": "Пример мода", "descriptionFile": "russian.txt" },
    "schinese": { "title": "模组示例", "descriptionFile": "schinese.txt" }
  }
}
```

For a single `english.txt`, omit the manifest and pass `--title 'Example Mod'`. The CLI reads UTF-8, treats a leading BOM as an encoding marker and preserves BBCode, whitespace, line endings and identifiers. Allowing for the terminating NUL, titles can contain up to 128 UTF-8 bytes and descriptions up to 7,999. [Steamworks field limits](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemTitle)

## Commands

- `preview` validates the files and shows the AppID, item ID, title and full description for each selected language. Use `inspect` to check that the item exists.
- `inspect` checks the item ID and AppID, shows the English title and checks ownership. It compares Russian and Simplified Chinese with English by default. Use `--language` to select one language for comparison.
- `verify` compares each saved field with the local text, including whitespace and line endings. A mismatch takes priority over a possible English fallback in the same language. [Steam query options](https://partner.steamgames.com/doc/api/ISteamUGC#SetLanguage)
- `publish` checks ownership and the license, displays the title and languages and asks for the numeric ID. For each language it calls `SetItemUpdateLanguage`, `SetItemTitle`, `SetItemDescription` and `SubmitItemUpdate`. It reports Steam acceptance and read-back verification separately. [Workshop updates](https://partner.steamgames.com/doc/api/ISteamUGC#SubmitItemUpdate)
- `languages` lists 31 Steamworks client language codes. Valve notes platform limitations for Arabic. [Steam language codes](https://partner.steamgames.com/doc/store/localization/languages)

To publish, run the command with `--apply`. Check the item title and type the displayed numeric ID. Press Enter on an empty line to cancel. An incorrect ID also cancels the upload.

```powershell
./SteamWorkshopTranslations.exe publish $item $translations --apply
```

Use `--language russian` with `preview`, `verify` or `publish` to select just Russian. Uploads stop at the first error. Earlier updates may persist and a timeout leaves the last outcome unknown. Run `verify` before retrying the affected language. If a freshly accepted update differs on read-back, verify again once Steam has refreshed its data.

| Exit code | Meaning |
|---|---|
| `0` | Success. For verification, all fields matched and localized fields differed from English. |
| `2` | Invalid arguments, manifest or files. |
| `3` | Mismatch or possible English fallback. Check upload acceptance separately. |
| `4` | Steam, target validation or upload error. Check each language for partial success. |
| `5` | Upload canceled at confirmation. |

## Limitations and testing

Steamworks supports `SetItemUpdateLanguage`. The documented SteamCMD VDF keys omit a language selector. A separate publishing AppID requires authorization from the game developer and Steam Cloud quotas for both apps. This tool uses the game’s local context and checks the returned AppID. Steam enforces permissions. A successful read does not guarantee upload access. [SteamCMD and separate applications](https://partner.steamgames.com/doc/features/workshop/implementation#SteamCmd)

Mock tests cover partial language sets, both interfaces, confirmation and partial failures. Live publishing and read-back were tested for English, Russian and Simplified Chinese. Verification reports possible English fallback separately. The upload summary reports what Steam accepted.

Remove Steam account IDs and personal paths before sharing logs in GitHub Issues.

## Rights and dependencies

Rights to the project code are reserved by its copyright holder. The release ZIP includes the .NET and Steamworks.NET license notices. The Steamworks redistributable is bundled with the compiled application under Valve's SDK terms.
