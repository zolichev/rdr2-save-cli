# JSON contract v1

[Commands](../README.md) · [Русский](format.ru.md) · [JSON Schema](../schema/document.json) · [Section JSON Schema](../schema/section.json) · [Example patch](../examples/patch.json)

Use UTF-8. Keys are case-sensitive. Avoid comments, trailing commas, duplicate keys, quoted numbers and null edits. Hashes and IDs use uppercase hex strings with leading zeroes. Money uses whole cents. Decimals use a point. Input limits are 32 MiB for JSON and 16 MiB for a save. The schema validates document shape. The CLI additionally checks keys and limits against the exact source save.

## Full document

| Key | Contents |
|---|---|
| `format` | Literal `rdr2-save/v1` |
| `sourceSha256` | 64 hexadecimal digits identifying the original file |
| `originalBase64` | Complete original save bytes, preserving unknown blocks. Keep unchanged |
| `snapshot` | Read-only description of the original. It stays unchanged when you edit values. Export the resulting save for an updated snapshot |
| `values` | All editable values. Preserve every key and nested dictionary |

`snapshot.summary` contains the title, UTC timestamp, record and unique completed mission counts, gold count, `byKind` totals, completed encounter type count and stack count. `cashCents` or `honor` are null if no unambiguous record is available. `completedMissions` includes unique codes with results of 2 or higher. Individual mission `timestamp` values are raw game numbers. Do not treat them as UTC dates.

Each `snapshot.missions[]` record has a zero-based `index`, an eight-digit name `hash`, a `code` or fallback hash, and a `kind` of `Story`, `Side`, `Stranger`, `Bounty`, `CampRequest`, `Other` or null. Chapters 7 and 8 are the epilogues. The raw `result` is 0 or 1 for uncounted entries, 2 for completion without a medal, and 3–5 for bronze through gold on graded missions. When `medal` is null, the raw number alone cannot establish a medal. Each objective has `id`, `label` and `completed`. Follow `editable`. Duplicate, unknown and ambiguous entries can be read-only.

`snapshot.inventory` covers satchel, trapper and Pearson stacks. `id` is a 16-digit stack identifier and `slot` an eight-digit container hash. `inventory SAVE` provides a broader listing with parent IDs. `encounters[]` holds the code, title, completion count and `done` status. The list can be null on unknown layouts. `bounties` holds stored regional amounts without changing wanted flags. `fieldInfo` maps each exact field name to its label, type and write limits.

## Editable values

| Key | Allowed edit |
|---|---|
| `title` | 1–127 UTF-16 code units without control characters. Changes the caption only |
| `cashCents` | 0–99,999,999,999. Omitted if no wallet is available |
| `honor` | Plus or minus `snapshot.summary.honorLimit`, normally 240 or 320. May be omitted |
| `missions.CODE` | Array of unique completed objective IDs for that mission, or the string `gold` |
| `stacks.ID` | Quantity in an existing editable stack, 1–9999. In-game carrying limits can differ |
| `fields` | Dictionary with literal dots in keys, e.g. `values.fields["player.staminaXp"]` |

An objective array **replaces the whole list**. An empty array clears objectives while preserving mission completion. For a changed checklist all objectives give gold, at least half gives silver and fewer gives bronze. Gold can advance Gold Rush. Lowering a medal does not decrement it. Objective IDs can repeat across missions. Regular import preserves mission identities, order and timestamps. A growing list may increase file size.

### Fields dictionary

`fields SAVE` displays `{value, info}` per key. Write only the value into a patch. `integer` is an integer, `float32` is finite single precision, `boolean` is a JSON boolean and `utf8` is a string with a byte limit. Keep source precision when processing JSON. Use short decimal representations for floats. Verification rejects values that differ on read-back.

| Prefix | Meaning and limits |
|---|---|
| `player.` | `savedHealth` 0–1000, `healthCore`, `staminaCore`, `deadEyeCore` 0–100, three `Xp` values 0–1100 and `weight` −100 to 100. Existing XP above the limit may be left unchanged |
| `camp.` and `world.` | Camp money in cents when both mirrors agree. `Hour`, `Minute`, `Second` set the game clock |
| `challenges.` | Nine `SP_CHAL_*_ROOT` ranks from 0 to 10. Current objective progress, picked plants and rewards are separate |
| `book.` | Compendium flags by category and hash. `Animal` tracks study and discovery, `Herb`, `Fish`, `Horse` track study, `Weapon` and `Equipment` record ownership. `Gang` has a numeric member kill count |
| `cards.` | `CMPNDM_*` collection flag, 0 or 1. Does not grant spare cards, mail sets or claim rewards |
| `animals.` | Existing `AT_*` counters for `KILLED`, `TRACKED`, `SKINNED`, `PLUCKED`, `COLLECTED`, `COOKED`. Animal codes and compendium hashes are separate identifiers |
| `horses.` | Horse ID, `Name`, `BondingXp` 0–9999, `Dirty` and `Hungry` 0–100. Renaming requires a unique match in two stores. Use distinct names of up to 63 UTF-8 bytes |
| `weapons.` | Weapon instance ID and `Degradation`, `Rust`, `Soot`, `Dirt` from 0 to 1 |
| `activities.` | One-based indices from 01, flags `offered` and `performed` encoded as 0 or 1 |
| `stats.` | Selected integer counters including `KILLS`, `HEADSHOTS`, `BATHS_TAKEN`. Missing records are not created |

## Patch

Replace the example digest and choose only codes found in the current export.

```json
{
  "format": "rdr2-patch/v1",
  "sourceSha256": "0000000000000000000000000000000000000000000000000000000000000000",
  "values": {
    "cashCents": 432109,
    "missions": { "IND1": ["D60A88C3"] },
    "fields": {
      "world.Hour": 9,
      "challenges.SP_CHAL_HERB_ROOT": 8
    }
  }
}
```

`values` may contain any subset of available keys. Both `plan` and `apply` return `changes[]` with `path`, `from`, `to`, plus predicted `sha256`, `bytes` and `output`. The preview has a null output. Changes are logical edits. Related counters, checksums and block positions may update automatically.

`review` accepts Rockstar `challengeRanks`, `cigCards`, `animals` and optional `challengeProgress` at the root or inside `result`. `additions` includes only rank increases and missing card flags. `conflicts` lists higher current values. `unmatched` lists missing fields. Partial challenges and differences between existing animal counters are informational. Zeroes from the account do not overwrite local stats.

## Player position

`position SAVE` returns the file SHA-256, `copies.code1`, `copies.code2`, `copies.s000` and `consistent`. When the three vectors agree, `position` holds their shared XYZ coordinates. Otherwise it is null and moves are refused. Only a sparse patch accepts `values.position`. Supply all three numeric axes. The CLI accepts X and Y from −10000 to 10000 and Z from −500 to 3000. Values round to float32. These bounds cannot detect terrain, water or mission triggers.

The [sample patch](../examples/position.json) uses [Flatneck Station coordinates](https://github.com/Dimmies/redm-locations/blob/master/locations). Choose a known elevation. Keep the original file and check the actual spawn after loading. Horse records and quest flags are left alone. The game may adjust the location or move the horse on load.

```powershell
$view = & $cli position $save | ConvertFrom-Json
if (!$view.consistent) { throw 'Position records disagree' }
$patch = Get-Content .\examples\position.json -Raw | ConvertFrom-Json
$patch.sourceSha256 = $view.sha256
$patch | ConvertTo-Json -Depth 6 | Out-File -NoClobber .\move.json
& $cli plan $save .\move.json
& $cli apply $save .\move.json .\moved.sav
& $cli verify .\moved.sav
& $cli position .\moved.sav
```

## Quest research

`quests SAVE [CODE|KIND]` reads the S001 script table independently of the CODE mission history. Output includes `sha256`, total `slots`, `unique` nonzero hashes, excluded duplicate hashes in `ambiguous` and filtered `quests[]`. Each row includes `code`, `kind`, an eight-digit `hash`, raw `script` values and `history[]` with `resultCode` and `timestamp`. Unknown codes appear as hashes. An empty array means no matching unambiguous entry. History-only events are available through `missions`.

The script fields `flags`, `state`, `count`, `aux1`, `aux2` and `stamp` are signed integers in storage order, with the hash stored before the stamp. Their labels are provisional. Treat the stamp as an opaque game value. Observed states include 0, 1 and 5. Some records with 5 have no matching result. A recorded step can also be the start of a longer quest line.

`quest-diff BEFORE AFTER` returns both hashes, `changed[]` with `code`, `from`, `to` and lists of unique codes found on just one side (`onlySource`, `onlyTarget`). It compares matching S001 rows and their history. Check items with `inventory` separately.

```powershell
$before = '.\saves\before'
$after = '.\saves\after'
& $cli quests $before Stranger
& $cli quests $after RCAL11
& $cli quest-diff $before $after
& $cli quest-plan $before $after RCAL11
& $cli quest-import $before $after RCAL11 .\trial.sav
& $cli verify .\trial.sav
& $cli quest-diff $before .\trial.sav
```

**Experimental transfer** supports the initial recorded step of `RCAL11` or `RRTL1`. Save immediately before the conversation and again after it. Use the same playthrough. The donor must have the same prior history hashes and timestamps plus exactly the selected result (raw code 3). The CLI checks the observed script transition from state 1 to 5 (also 0 to 5 for `RCAL11`), copies count and stamp, appends the history result and updates stat `2E1BCB86`. For `RCAL11` it also creates four gunslinger photographs with fresh IDs and copies the observed fields below. The title, clock and unrelated script rows stay unchanged. Other changes in the world may still be missing.

The RCAL11 row’s `observed` object shows `conversation`, `photo`, `conversationListed` (index 26) and `emmetListed` (index 84) from S000 plus `eventStamp` and `eventFlags` from S003. A null value means the layout or event list could not be validated. The first stage transfer removes index 26 by moving the last item into its slot.

### Emmet Granger’s marker

Use the patch-only key `revealEmmet: true` immediately after talking to Levin. RCAL11 must be the last history entry, with all four photos in the satchel and supported script fields. The CLI rejects unsupported states.

```powershell
$slot = '.\saves\after-levin'
$q = & $cli quests $slot RCAL11 | ConvertFrom-Json
$q.quests
@{ format = 'rdr2-patch/v1'; sourceSha256 = $q.sha256; values = @{ revealEmmet = $true } } |
  ConvertTo-Json -Depth 4 | Out-File -NoClobber .\emmet.json
& $cli plan $slot .\emmet.json
& $cli apply $slot .\emmet.json .\eg.sav
& $cli verify .\eg.sav
& $cli quest-diff $slot .\eg.sav
```

In the game test, changing only `photo` from 0 to 2 left the marker hidden. Appending 84 to the S000 list and increasing the count as well made EG appear. The CLI locates the next free slot dynamically. A repeat on the resulting file leaves it unchanged. The earlier photo-only edit can be repaired using the same patch. History and inventory remain unchanged. The test covered marker visibility only.

For a matched donor pair, `quest-plan B C RCAL11` and `quest-import B C RCAL11 NEW_SAVE` perform the same update. B is immediately after the conversation. C is after inspecting only Emmet’s photo, with identical history and matching event data.

Compare `sourceSha256`, `donorSha256`, `sha256` and `changes` between plan and import. The output must be new. Use a disposable slot and test the journal, markers and next interaction before and after a game save and reload. A byte round trip alone cannot establish gameplay behavior.

## Equipment and map

These experimental commands work on copies of PC story saves. Test loading, saving and reloading in the game. A successful `verify` checks the file format and byte round trip only.

### New stacks

`supplies SAVE` returns `sha256` and a `supplies` array. Use the exact uppercase `name` with `canAdd=true`. Each `existing` entry contains a stack `id` and `quantity` in the primary satchel. Edit an existing quantity with `values.stacks`. Other containers remain independent. The CLI accepts positive integers up to `max` (999 for ammunition, 99 for other supplies). The game may enforce lower limits.

`addItems` and `revealMap` are optional keys in the `values` of a **patch only**. Omit unused keys. The [example](../examples/supplies.json) uses a placeholder digest. Choose missing items before creating your own patch. This example assumes the can of beans is missing.

```powershell
$catalog = & $cli supplies $save | ConvertFrom-Json
$catalog.supplies | Where-Object canAdd
$patch = @{
  format = 'rdr2-patch/v1'
  sourceSha256 = $catalog.sha256
  values = @{ addItems = @{ CONSUMABLE_BAKED_BEANS_CAN = 1 } }
}
$patch | ConvertTo-Json -Depth 5 | Out-File -NoClobber .\items.json
& $cli plan $save .\items.json
& $cli apply $save .\items.json .\items.sav
& $cli verify .\items.sav
& $cli supplies .\items.sav
```

Each `changes[]` entry for a new stack includes its new 16-digit hex `id`. Future edits can use this ID with the new file's digest. Empty requests, unknown codes, duplicates and out-of-range quantities fail the whole patch. The CLI does not simulate purchase events or grant perks.

### Full map

Run `map SAVE`. For each of two layers, `layers[]` reports `index`, `cells` (65536) and `fullyRevealed`. To reveal all fog, use `"values": { "revealMap": true }` in a patch. The CLI fills both 256 × 256 masks to maximum visibility. A repeat on the new save produces no map changes. This operation has no inverse. Keep the original file. Named locations, markers, fast travel and quest flags are separate.

### Weapon from a donor

```powershell
$donor = '.\saves\SRDR30012'
& $cli weapons $save
& $cli weapons $donor
$code = 'WEAPON_RIFLE_BOLTACTION'
& $cli weapon-plan $save $donor $code
& $cli weapon-import $save $donor $code .\armed.sav
& $cli verify .\armed.sav
& $cli weapons .\armed.sav
```

Select one exact `name` with `donorCandidate=true` that is absent from the recipient. `weapons[]` includes the instance `id`, item `hash`, `slot` and descendant count `components`. Unknown names use a hex hash. Only recognized primary instances are candidates. The plan checks record layouts and the component tree. It copies weapon state and parts with fresh IDs under the recipient's carried weapons. It does not equip the weapon, add ammunition, unlock shops or rewrite the compendium.

Both operations read both files afresh. Check that `sourceSha256`, `donorSha256`, predicted output `sha256` and `changes` match between preview and import. The output path must be new. For multiple transfers, use each verified output as the next input.

## Section research

`sections SAVE NAME` lists one-based PMAP blocks with `dataBase64` and PSCH schemas. Field offsets are relative to the containing structure. `section-export` produces a separate `rdr2-section/v1` document with the digest, `section`, immutable hint dictionary `labels` and complete `values` map. Each slash-separated path contains block number, structure hash, zero-based instance, a chain of field hashes and type `bool`, `i32`, `u32` or `f32`. This covers recognized scalar types including embedded structures. Pointers, schema definitions, strings and arbitrary byte writes are excluded.

```powershell
& $cli sections $save
& $cli section-export $save S000 .s000.json
& $cli section-plan $save .s000.json
& $cli section-import $save .s000.json .	est.sav
```

**Experimental mode**. Checks the source SHA-256, exact keys, types, readability and serialization. Skips normal editor constraints and dependency synchronization. Even a correctly typed value can break a quest. Prefer full exports or patches for routine work. A hash alone cannot establish a field's meaning. Never transplant paths between saves.
