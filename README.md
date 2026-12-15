# SteamWorkshopTranslations

Консольная утилита для Windows x64. Обновляет названия и описания существующей работы Steam Workshop для Project Zomboid (AppID `108600`). Принимает ссылку Workshop или числовой `PublishedFileId` и последовательно отправляет языки из входных данных. Если в наборе есть `english`, `russian` и `schinese`, они идут в этом порядке перед остальными языками.

## Первый запуск / First run

Откройте PowerShell в папке с утилитой и запустите `./SteamWorkshopTranslations.exe --help`. В справке есть команда настройки Steam и примеры первого предпросмотра.

Open PowerShell in the app folder and run `./SteamWorkshopTranslations.exe --help`. The help includes the Steam setup command and a first preview example.

## Сборка и подключение к Steam

Для сборки нужен .NET 10 SDK x64. Предпросмотр работает сразу после сборки.

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
Set-Location ./bin/Release/net10.0
./SteamWorkshopTranslations.exe --help
```

Для команд `inspect`, `verify` и `publish` положите совместимую 64-разрядную `steam_api64.dll` рядом с EXE. Для управляемой обёртки Steamworks.NET 2024.8.0 подходит DLL из [соответствующего выпуска Standalone](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2024.8.0). Нужен экспорт `SteamAPI_SteamUGC_v020`. DLL другой версии, в том числе из установленной игры, может иметь другой набор интерфейсов.

В том же каталоге создайте локальный файл контекста Steam и запускайте утилиту из этого каталога. Откройте обычный клиент Steam под тем же пользователем Windows и войдите в аккаунт. Для отправки утилита проверяет владельца работы и лицензию для AppID 108600. [Инициализация Steamworks API](https://partner.steamgames.com/doc/sdk/api#initialization)

```powershell
Set-Content -LiteralPath steam_appid.txt -Value '108600' -Encoding ascii
```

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

```powershell
$item = Read-Host 'Ссылка Steam Workshop или PublishedFileId'
$translations = Read-Host 'Папка переводов'

./SteamWorkshopTranslations.exe preview $item $translations
./SteamWorkshopTranslations.exe inspect $item
./SteamWorkshopTranslations.exe inspect $item --language ukrainian
./SteamWorkshopTranslations.exe verify $item $translations
./SteamWorkshopTranslations.exe languages
```

- `preview` выводит название и полное описание для каждого выбранного языка, проверяет входные файлы и выводит целевые AppID и PublishedFileId. Для проверки существования работы используйте `inspect`.
- `inspect` по умолчанию запрашивает `english`, `russian` и `schinese`. С `--language` сравнивает один указанный язык с английской выдачей. Команда проверяет PublishedFileId и AppID и показывает текущее английское название и принадлежность работы текущему аккаунту.
- `verify` посимвольно сверяет название и полное описание со Steam, включая пробелы и переносы. Для каждого поля показывает точное совпадение, возможную подстановку английского или расхождение. Отдельный итог считает языки по результатам сверки. Язык с расхождением учитывается как расхождение, даже если совпадение второго поля неоднозначно. [Параметры запросов ISteamUGC](https://partner.steamgames.com/doc/api/ISteamUGC#SetLanguage)
- `publish` проверяет владельца и лицензию, показывает заголовок карточки и выбранные языки. После подтверждения числовым ID вызывает `SetItemUpdateLanguage`, `SetItemTitle`, `SetItemDescription` и `SubmitItemUpdate` для каждого языка. По завершении отправки показывает количество подтверждений Steam и отдельный результат сверки. [Обновление работы Steam Workshop](https://partner.steamgames.com/doc/api/ISteamUGC#SubmitItemUpdate)
- `languages` выводит 31 код из списка языков для клиентского Steamworks API. Для арабского Valve указывает особые ограничения поддержки платформой. [Коды языков Steam](https://partner.steamgames.com/doc/store/localization/languages)

Для отправки запустите команду с `--apply`, проверьте показанное название и введите числовой ID карточки. Пустой ввод или другой ID отменяет операцию.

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

Для проверки последовательности, частичных ошибок и неполных наборов языков тесты используют имитацию Steam. В контексте Project Zomboid реальный сервер подтвердил три текстовых обновления по языкам `english`, `russian` и `schinese`. Повторное чтение подтвердило три описания и английское название. Русское и китайское названия совпадали с английским, поэтому отдельное хранение этих названий сверка подтвердить не смогла. Для остальных языков отправка на реальный сервер пока не проверялась.
