# Зависимости и воспроизводимость / Dependencies and reproducibility

| Component | Revision | Use |
|---|---|---|
| [RDR2SaveEditor](https://github.com/mustafayurdakul/RDR2SaveEditor/tree/f66ccffaea7ac0233fe9428bc1b89bcac10cad47) | `f66ccffaea7ac0233fe9428bc1b89bcac10cad47` | Local compile-time linkage of selected Core files. File structures, checksums, mission catalog, objectives, inventory, stats |
| [Universal Save Editor](https://github.com/Lucasifium/universal-save-editor/releases/tag/v1.0.1) | `1.0.1 windows-x64` | Unmodified helper, bundled in local builds. Standard CLI decode/encode on disposable copies |
| [Compendium labels](https://github.com/Lucasifium/universal-save-editor/blob/6be3cf286caea55b5c51d0823be7a306855b0c2b/src/fmt/rdr2_compendium.rs) | `6be3cf286caea55b5c51d0823be7a306855b0c2b` | Label and gun name lookup. See credits in upstream data and [RDR2 format reference](https://github.com/Lucasifium/universal-save-editor/blob/6be3cf286caea55b5c51d0823be7a306855b0c2b/src/fmt/rdr.rs) |
| `data/codes.txt` | Local identifier list | Unique card, animal and weapon codes from the supplied progression export. No account data, timestamps or counter values |

## Русский

Сборка предназначена для локального использования. В Git не входят файлы сохранений, исходный код сторонних проектов и бинарные зависимости. Контрольные суммы скачиваемых файлов зафиксированы в `build.ps1`. Для адаптера `SaveFile` важна точная версия Core. CLI использует его парсер и собственный адаптер. Модули поиска ключей, чтения памяти игры, профилей и графический интерфейс не включаются.

Перед распространением сборки проверьте права на все зависимости. В использованной ревизии RDR2SaveEditor отсутствует явно указанная лицензия. У Universal Save Editor указана GPL-3.0-or-later, у отдельных данных есть дополнительные указания об авторстве. Наличие открытого репозитория само по себе не даёт разрешения публиковать производный бинарный файл. Сборка не публиковалась.

## English

This is a local build. Git excludes saves, third-party source trees and binaries. Download checksums are pinned in `build.ps1`. The `SaveFile` adapter depends on the exact Core revision. The CLI uses the parser through a local adapter. It excludes key lookup, game-memory, profile discovery and UI modules.

Review distribution rights before sharing a build. No explicit license was found in the pinned RDR2SaveEditor checkout. Universal Save Editor declares GPL-3.0-or-later and individual datasets have additional credits. Public repository access by itself does not grant permission to publish a derived binary. This build has not been published.
