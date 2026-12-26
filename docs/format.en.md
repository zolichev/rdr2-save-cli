# JSON contract v1

[Commands](../README.en.md) · [Русский](format.ru.md) · [JSON Schema](../schema/document.json) · [Section JSON Schema](../schema/section.json) · [Example patch](../examples/patch.json)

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

## Section research

`sections SAVE NAME` lists one-based PMAP blocks with `dataBase64` and PSCH schemas. Field offsets are relative to the containing structure. `section-export` produces a separate `rdr2-section/v1` document with the digest, `section`, immutable hint dictionary `labels` and complete `values` map. Each slash-separated path contains block number, structure hash, zero-based instance, a chain of field hashes and type `bool`, `i32`, `u32` or `f32`. This covers recognized scalar types including embedded structures. Pointers, schema definitions, strings and arbitrary byte writes are excluded.

```powershell
& $cli sections $save
& $cli section-export $save S000 .s000.json
& $cli section-plan $save .s000.json
& $cli section-import $save .s000.json .	est.sav
```

**Experimental mode**. Checks the source SHA-256, exact keys, types, readability and serialization. Skips normal editor constraints and dependency synchronization. Even a correctly typed value can break a quest. Prefer full exports or patches for routine work. A hash alone cannot establish a field's meaning. Never transplant paths between saves.
