# RDR2 Save CLI

[Русский](README.ru.md) · [JSON reference](docs/format.en.md) · [Agent guide](AGENTS.md) · [Schema](schema/document.json)

## Required before opening a save — install the codec

**Reading and writing saves requires Universal Save Editor v1.0.1 for Windows x64.** The codec is distributed separately. Extract the ZIP, open PowerShell 7 in the folder containing `rdr2-save.exe` and run this command once per Windows user.

```powershell
.\install-codec.ps1
```

The script downloads the codec and verifies its SHA-256. The CLI includes .NET. [Offline installation and custom paths](DEPENDENCIES.md)

## Overview

A local command line tool for Red Dead Redemption 2 Story Mode PC slots (`SRDR3xxxx`, RSAV v3). It compares mission history to Rockstar exports and edits objectives, medals, inventory and player data. PS4 containers, Red Dead Online and profile files are outside its scope.

### New in 1.4.0

`position SAVE` reads three copies of the saved player coordinates. The experimental `values.position` patch moves them together. Use a separate manual slot. Check the actual spawn in game. [Position example](docs/format.en.md#player-position)

### New in 1.3.2

Reveal Emmet Granger’s **EG** marker without a donor using the patch key `revealEmmet`. Start with a save immediately after talking to Levin, with all four photographs. A separate PC test transferred the opening stage of `RCAL11` into a pre-conversation save. The quest appeared in the log, all four photos were present and EG remained visible after saving and reloading. The encounter itself remains unverified. [Patch example and quest transfers](docs/format.en.md#quest-research)

### Equipment and map

Create missing stacks in the primary satchel, reveal both map layers or copy a supported weapon and its components from a donor slot. These operations are **experimental**. The checks cover the save structure and byte round trip. Test on a separate slot in the game and reload after saving. No additional editor is required. [Examples and limitations](docs/format.en.md#equipment-and-map)

## Get started

Work on a copy of a slot. Place a copy named `SRDR30011` in a new `saves` folder next to the executable or adjust the paths below. The examples use PowerShell 7. Output paths must be new and their parent directories must exist.

```powershell
$cli = '.\rdr2-save.exe'
$save = '.\saves\SRDR30011'
& $cli --help
& $cli info $save
& $cli verify $save
& $cli missions $save IND1
& $cli export $save .\slot.json
& $cli validate .\slot.json
& $cli import .\slot.json .\copy.sav
(Get-FileHash $save).Hash -eq (Get-FileHash .\copy.sav).Hash
```

`verify` rebuilds the save and compares every byte. An unchanged import returns the exact source bytes. Edit only `values` in a full export. `validate` previews changes and the resulting hash without writing a save. The JSON contains the entire save. Keep it private and out of Git.

Run `.\examples\preview.ps1 -Save $save` to preview a title change without saving. [patch.json](examples/patch.json) uses a placeholder digest. [target.json](examples/target.json) is a fictional comparison target. Replace it with your own data before applying suggestions.

## Small patch

This selects a completed mission with an editable checklist. `gold` fills all objectives. If both the medal and the list already match, the change list is empty.

```powershell
$report = & $cli missions $save | ConvertFrom-Json
$m = $report.missions | Where-Object editable | Select-Object -First 1
if (!$m) { throw 'No editable mission' }
$patch = @{
    format = 'rdr2-patch/v1'
    sourceSha256 = $report.sha256
    values = @{ missions = @{ ($m.code) = 'gold' } }
}
$patch | ConvertTo-Json -Depth 10 | Set-Content .\edit.json -Encoding utf8
& $cli plan $save .\edit.json
if ($LASTEXITCODE) { throw 'Invalid plan' }
& $cli apply $save .\edit.json .\edited.sav
& $cli verify .\edited.sav
& $cli missions .\edited.sav $m.code
```

## Commands

| Command | Result |
|---|---|
| `info SAVE` | SHA-256, title, time, cash, honor and counts |
| `verify SAVE` | Check checksums, parse, rebuild and compare bytes |
| `catalog` | Known mission codes, titles, categories and chapters |
| `missions SAVE [CODE or KIND]` | Recorded missions, medals and objectives. Omit the filter for all records |
| `quests SAVE [CODE or KIND]` | S001 records with raw script fields and matching history. Also accepts an eight-digit hex hash |
| `quest-diff SAVE OTHER` | Changed script or history values by unique mission hash |
| `quest-plan SAVE DONOR CODE` | Preview a limited stage transfer |
| `quest-import SAVE DONOR CODE NEW_SAVE` | Write the experimental result to a new file |
| `compare SAVE TARGET.json` | Shared count, missing and extra mission codes |
| `rank DIR TARGET.json [story]` | Scan `SRDR3xxxx` and `.bak` recursively, group identical copies and report errors |
| `review SAVE ROCKSTAR.json [NEW_PATCH.json]` | Compare challenge ranks, cigarette cards and recognized animal counters. Optional patch increases ranks and marks missing cards only |
| `encounters SAVE` | Random encounter counts |
| `inventory SAVE` | Generic inventory records, parents, slots and quantities |
| `supplies SAVE` | Supported stack names, existing IDs, limits and availability for `values.addItems` |
| `map SAVE` | Fully visible cells per layer. Use `values.revealMap: true` in a patch to reveal both |
| `weapons SAVE` | Carried weapon IDs, slots, component counts and donor candidates |
| `weapon-plan SAVE DONOR CODE` | Preview a weapon transfer and calculate both input hashes and the output hash |
| `weapon-import SAVE DONOR CODE NEW_SAVE` | Write a copy of SAVE with the selected weapon |
| `fields SAVE [PREFIX]` | Current values and write limits. Prefixes like `book.Animal.`, `horses.` and `challenges.` are case-sensitive |
| `stats SAVE` | Integer stat records with hashes, including unknown names |
| `export SAVE NEW.json` | Self-contained JSON |
| `validate FULL.json` and `import FULL.json NEW_SAVE` | Preview or write a full document |
| `plan SAVE PATCH.json` and `apply SAVE PATCH.json NEW_SAVE` | Preview or write a patch |
| `sections SAVE [NAME]` | List sections or inspect the selected schema and blocks |
| `section-export SAVE NAME NEW.json` | Experimental scalar export of one section |
| `section-plan SAVE SECTION.json` and `section-import SAVE SECTION.json NEW_SAVE` | Preview or write that section without checking game-specific dependencies |

`--help` and `--version` also return JSON. Exit 0 means success. On exit 1 read the JSON error on stderr. Inspect `errors` separately for `rank`. An empty filter result is valid.

## Story and side missions

```powershell
$target = '.\examples\target.json'
& $cli compare $save $target
& $cli rank .\saves $target story
& $cli review $save $target .\suggestion.json
& $cli plan $save .\suggestion.json
```

The target can hold `completedMissions` at the root, under `result`, or under `snapshot` in a full export. `score` is the sum of missing and extra codes, lower is better. The `story` sort minimizes extra story missions, then missing story missions, then total score. Grouping depends on the catalog. Ranking ignores mission order, active scripts, partial progress and the percentage in the title.

**Limits**. Editing medals cannot start, finish, roll back or insert a quest line. The regular editor preserves mission history. Ungraded entries support reading and comparison. Completed graded missions can have editable objectives. In tests XB36Hazard 0.4.1.0 displayed the expected medals but some objective checkmarks disagreed with the list read by the CLI. Test in a separate game slot, then save and reload. Ranks alone do not ensure rewards. Compendium flags do not grant inventory items. Game state can depend on multiple scripts. Some names use identifier fallbacks. Re-export older saves before editing because snapshot labels and available keys have changed.

## Build and test (source repository only)

Install PowerShell 7 and .NET SDK 10. Run `.\build.ps1`. A fresh build needs NuGet. Install the external codec before running integration tests. See [dependencies](DEPENDENCIES.md).

```powershell
.\build.ps1
node tests/integration.mjs .\saves\SRDR30011
node tests/sections.mjs .\saves\SRDR30011
node tests/loadout.mjs .\saves\SRDR30004 .\saves\SRDR30012
```

Tests were run with Node.js 24. Provide your own PC save with a wallet, a mission with at least two objectives and an editable stack. Tests use temporary directories. The repository excludes game saves.

The loadout test needs an early slot with some fog, a supported stack and space for at least one missing item in each supply category. The second slot must have a supported firearm missing from the first.

To test a matched quest pair, run `node tests/quests.mjs BEFORE AFTER RCAL11`. Optionally append a third save taken after inspecting the photograph. For the other quest use `node tests/quests.mjs BEFORE AFTER RRTL1`.

## License

The project's original code and documentation are available under the [MIT License](LICENSE), including commercial use and distribution in source or binary form, without warranty. Keep the copyright and permission notices with copies. [Third-party components](DEPENDENCIES.md) retain their own terms, including when bundled in the executable.
