# SteamWorkshopTranslations

Консольная утилита для Windows x64. Обновляет названия и описания существующей работы Steam Workshop для Project Zomboid (AppID `108600`). Принимает ссылку Workshop или числовой `PublishedFileId` и последовательно отправляет языки из входных данных. Если в наборе есть `english`, `russian` и `schinese`, они идут в этом порядке перед остальными языками.

Windows x64 command-line tool for updating localized titles and descriptions of existing Project Zomboid Steam Workshop items (AppID `108600`).

## Скриншоты / Screenshots

На кадрах показан реальный вывод утилиты с тестовыми данными и имитацией ответов Steam. / These screenshots show real CLI output with sample data and simulated Steam responses.

![Демо: Steam принял три обновления, обратное чтение подтвердило два языка и отметило возможную подстановку английского. Demo: three updates accepted, two languages verified, one possible English fallback.](docs/images/upload-and-verification.png)

Утилита отдельно показывает принятие обновлений и сверку прочитанного текста. / The CLI reports upload acceptance and read-back verification separately.

![Демо предпросмотра трёх языков и запроса на подтверждение ID карточки. Demo of a three-language preview and the Workshop item ID confirmation prompt.](docs/images/preview-and-confirmation.png)

Перед отправкой можно просмотреть переводы и подтвердить ID карточки. / Before publishing, preview the translations and confirm the Workshop item ID.

## Первый запуск / First run

Скачайте ZIP для Windows x64 из [последнего релиза](https://github.com/i218/SteamWorkshopTranslations/releases/latest) и распакуйте его целиком. Среда .NET входит в ZIP. Откройте PowerShell в папке утилиты и начните с предпросмотра.

Download the Windows x64 ZIP from the [latest release](https://github.com/i218/SteamWorkshopTranslations/releases/latest) and extract it. The ZIP includes the .NET runtime. Open PowerShell in the app folder and start with a preview.

```powershell
./SteamWorkshopTranslations.exe --help
$item = Read-Host 'Steam Workshop URL or PublishedFileId'
$translations = Read-Host 'Translation folder'
./SteamWorkshopTranslations.exe preview $item $translations
```

Для папки с одним `english.txt` добавьте `--title 'Example Mod'`. Для нескольких языков используйте [пример манифеста](#входные-файлы). Предпросмотр работает без Steam.

For a folder containing only `english.txt`, add `--title 'Example Mod'`. For multiple languages, use the [sample manifest](#входные-файлы). Preview works offline.

## Подключение к Steam / Steam setup

Войдите в настольный Steam с лицензией Project Zomboid. Создайте локальный файл контекста в папке утилиты и запускайте команды оттуда. Для публикации используйте аккаунт владельца работы. [Инициализация Steamworks API](https://partner.steamgames.com/doc/sdk/api#initialization)

Sign in to desktop Steam with a Project Zomboid license. Create the local context file in the app folder and run the commands from there. Publishing requires the item's owner account.

```powershell
Set-Content -LiteralPath steam_appid.txt -Value '108600' -Encoding ascii
./SteamWorkshopTranslations.exe inspect $item
./SteamWorkshopTranslations.exe verify $item $translations
```

## Сборка из исходников / Build from source

Для сборки нужен .NET 10 SDK x64. Предпросмотр работает сразу после сборки.

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
Set-Location ./bin/Release/net10.0
./SteamWorkshopTranslations.exe --help
```

Для команд `inspect`, `verify` и `publish` положите совместимую 64-разрядную `steam_api64.dll` рядом с EXE. Для управляемой обёртки Steamworks.NET 2024.8.0 подходит DLL из [соответствующего выпуска Standalone](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2024.8.0). Нужен экспорт `SteamAPI_SteamUGC_v020`. DLL другой версии, в том числе из установленной игры, может иметь другой набор интерфейсов.

Build with the x64 .NET 10 SDK. To use Steam commands from a source build, place the compatible `steam_api64.dll` from the linked Steamworks.NET Standalone release beside the EXE and follow the Steam setup above.

## Входные файлы

В папке переводов `localizations.json` описывает названия и соответствующие файлы. В `languages` достаточно одной записи на любом поддерживаемом языке. Отсутствующие записи пропускаются. Если запись есть, её файл обязателен. Поле `primaryLanguage` сохраняет значение `english` для английской выдачи Steam, используемой при сверке. Имена файлов задаются относительно этой папки. Необязательное поле `sha256` сверяется с байтами исходного файла, включая BOM и переносы строк.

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

Если в папке есть только `english.txt`, передайте английское название через `--title 'Example Mod'`. Файлы читаются как UTF-8. Начальный BOM используется как маркер кодировки. BBCode, пробелы, переносы строк и любые идентификаторы в тексте передаются в исходном виде. Утилита проверяет длину полей в байтах UTF-8 с местом для завершающего NUL: название до 128 байт, описание до 7999 байт. [Ограничения полей ISteamUGC](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemTitle)

## Команды

- `preview` выводит название и полное описание для каждого выбранного языка, проверяет входные файлы и выводит целевые AppID и PublishedFileId. Для проверки существования работы используйте `inspect`.
- `inspect` по умолчанию запрашивает `english`, `russian` и `schinese`. С `--language` сравнивает один указанный язык с английской выдачей. Команда проверяет PublishedFileId и AppID и показывает текущее английское название и принадлежность работы текущему аккаунту.
- `verify` посимвольно сверяет название и полное описание со Steam, включая пробелы и переносы. Для каждого поля показывает точное совпадение, возможную подстановку английского или расхождение. Отдельный итог считает языки по результатам сверки. Язык с расхождением учитывается как расхождение, даже если совпадение второго поля неоднозначно. [Параметры запросов ISteamUGC](https://partner.steamgames.com/doc/api/ISteamUGC#SetLanguage)
- `publish` проверяет владельца и лицензию, показывает заголовок карточки и выбранные языки. После подтверждения числовым ID вызывает `SetItemUpdateLanguage`, `SetItemTitle`, `SetItemDescription` и `SubmitItemUpdate` для каждого языка. По завершении отправки показывает количество подтверждений Steam и отдельный результат сверки. [Обновление работы Steam Workshop](https://partner.steamgames.com/doc/api/ISteamUGC#SubmitItemUpdate)
- `languages` выводит 31 код из списка языков для клиентского Steamworks API. Для арабского Valve указывает особые ограничения поддержки платформой. [Коды языков Steam](https://partner.steamgames.com/doc/store/localization/languages)

Для отправки запустите команду с `--apply`, проверьте показанное название и введите числовой ID карточки. Пустой ввод или другой ID отменяет операцию.

To publish, run the command with `--apply`. Check the item title and type the displayed numeric ID. Press Enter on an empty line to cancel.

```powershell
./SteamWorkshopTranslations.exe publish $item $translations --apply
```

Выбор одного языка через `--language russian` доступен для предпросмотра, сверки и отправки. При ошибке отправка останавливается. Ранее подтверждённые изменения могут сохраниться, а при таймауте результат текущего вызова неизвестен. Используйте `verify` перед повторной отправкой нужного языка. Если сверка сразу после подтверждённой отправки показывает расхождение, её можно повторить отдельной командой после обновления данных Steam.

| Код выхода | Значение |
|---|---|
| `0` | Команда завершилась. При сверке все поля совпали и локализованные значения отличались от английских. |
| `2` | Ошибка аргументов, манифеста или входных файлов. |
| `3` | При сверке есть различия или возможная подстановка английского. Успех отправки указан отдельно. |
| `4` | Ошибка Steam, проверки работы или отправки. При частичном успехе ориентируйтесь на результаты по языкам в выводе команды. |
| `5` | Отправка отменена на этапе подтверждения карточки. |

## Ограничения и проверки

Valve описывает передачу языкового кода через `SetItemUpdateLanguage`. В документированных ключах VDF для SteamCMD параметра языка нет. Для отдельного собственного AppID Valve требует, чтобы разработчик основной игры разрешил ему публикацию в настройках Workshop и чтобы у обоих AppID была настроена квота Steam Cloud. Утилита использует локальный контекст самой игры, проверяет возвращённый AppID и не подменяет ограничения сервера. Успешный вход и чтение карточки в этом контексте не подтверждают, что Steam примет отправку. [SteamCMD и права отдельных приложений](https://partner.steamgames.com/doc/features/workshop/implementation#SteamCmd) · [Коды языков Steam](https://partner.steamgames.com/doc/store/localization/languages)

Тесты используют имитацию Steam для проверки неполных наборов языков, подтверждения карточки и частичных ошибок. Публикация и повторное чтение через Steamworks проверены для `english`, `russian` и `schinese`. Совпадение локализованного поля с английским учитывается отдельно как возможный fallback. Подтверждения отправки выводятся отдельно от результата сверки.

Live publishing and read-back were tested for English, Russian and Simplified Chinese. Verification reports possible English fallback separately. The upload summary reports what Steam accepted.

Перед отправкой журнала в GitHub Issues уберите из него SteamID и личные пути.

## Права и зависимости / Rights and dependencies

Права на собственный код проекта сохраняются за правообладателем. В релизном ZIP есть уведомления и лицензии .NET и Steamworks.NET. DLL Steamworks распространяется вместе с бинарной сборкой на условиях Valve. [Steamworks SDK Access Agreement](https://partner.steamgames.com/documentation/sdk_access_agreement/)

Rights to the project code are reserved by its copyright holder. The release ZIP includes the .NET and Steamworks.NET license notices. The Steamworks redistributable is bundled with the compiled application under Valve's SDK terms.
