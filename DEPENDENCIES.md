# Dependencies / Зависимости

## English

The .NET 10 SDK builds the x64 application. The executable includes the .NET runtime. The parser, record editors and JSON commands are compiled from this repository. No sibling checkout or external game data file is required to build.

Save I/O requires the standalone [Universal Save Editor v1.0.1 for Windows x64](https://github.com/Lucasifium/universal-save-editor/releases/tag/v1.0.1). Its executable and source data are excluded from this package. The helper is an independent program with its [own license](https://github.com/Lucasifium/universal-save-editor/blob/v1.0.1/LICENSE). It processes temporary files via its decode and encode commands. Only the installer downloads it. Install once per user, or point RDR2_CODEC at a verified executable. A different version or digest is rejected.

The lookup files in data contain game identifiers. Mission, item and encounter codes were collected from local save exports made with the previous CLI and the supplied Rockstar progression data. The compendium index groups observed hashes by record type. Selected names were matched using game identifiers, with hashes as fallbacks. No third-party label file or objective text table is bundled. The catalog covers the local sample set. A matching identifier does not prove that an item is owned.

## Русский

Для сборки нужен .NET 10 SDK. Среда .NET входит в EXE. Парсер, редакторы записей и команды JSON собираются из этого репозитория без соседних проектов и загрузки внешних справочников.

Для работы с файлами сохранений нужен отдельный Universal Save Editor v1.0.1 Windows x64 по ссылке выше. У него своя лицензия. Он вызывается командами decode и encode для временных копий. Скачивает программу только установочный скрипт. Можно указать существующий EXE через RDR2_CODEC. CLI сверяет его SHA-256 перед запуском.

Справочники в data содержат идентификаторы игры. Коды заданий, предметов и встреч собраны из локальных экспортов прежней версии CLI и выгрузки Rockstar. Индекс энциклопедии группирует встреченные хеши по типу записи. Для части хешей подобраны названия по игровым идентификаторам. Сторонние таблицы подписей и текстов целей не включены. Охват ограничен доступными образцами. Наличие кода в справочнике не означает владения предметом.

## PowerShell 7

~~~powershell
.\install-codec.ps1
# Offline / из локального файла
.\install-codec.ps1 -Source C:\Tools\UniversalSaveEditor.exe
# Session override / только для текущего сеанса
$env:RDR2_CODEC = 'C:\Tools\UniversalSaveEditor.exe'
~~~

Default path / Путь по умолчанию

    %LOCALAPPDATA%\Rdr2SaveCli\UniversalSaveEditor.exe

SHA-256

    936CA77C1E32830F000347401F61B934B749F041F79164916E1215AEB04CD6F1
