# RDR2 Save CLI — agent workflow / порядок работы агента

[RU](README.ru.md) · [EN](README.md) · [JSON RU](docs/format.ru.md) · [JSON EN](docs/format.en.md)

### Position / Координаты

Use `position SAVE` before and after a move. Require `consistent=true`, known XYZ and a new output file. Verify actual spawn in game.
Проверь `position SAVE` до и после перемещения. Нужны `consistent=true`, известные XYZ и новый файл результата. Место появления проверяется в игре.

## Русский

Для метки Эммета проверь `quests SAVE RCAL11` и четыре фотографии через `inventory SAVE`. Используй `values.revealEmmet: true` сразу после разговора. Из обычного состояния ожидай `photo` 0 → 2, добавление 84 в свободный слот списка S000 и увеличение счётчика на 1. Проверь `emmetListed=true` и неизменность истории. Не обобщай эту правку на других стрелков.

Для исследования заданий сравни `quests SAVE CODE`, `missions SAVE CODE` и `quest-diff BEFORE AFTER`. Поле `script.state` само по себе не доказывает прохождение. Для эксперимента с `RCAL11` или `RRTL1` нужны два последовательных сохранения одного прохождения. Сверь хеши и список правок между `quest-plan` и `quest-import`, затем запусти `verify` и `quest-diff` с результатом. Проверь в игре журнал, маркер и следующую встречу после перезагрузки. Без этой проверки сообщай только об изменениях данных.

Для чтения сейвов требуется отдельный Universal Save Editor 1.0.1 x64. Инструкции в [DEPENDENCIES.md](DEPENDENCIES.md). Для старых экспортов заново выполни `export`. Если показан только идентификатор, не придумывай название или условия цели.

В 1.2 операции с сумкой, картой и переносом оружия экспериментальные. Для `addItems` бери только строки `supplies` с `canAdd=true`. Если стопка есть, используй её ID в `stacks`. Применяй `revealMap: true` только по прямому запросу открыть всю карту. Для переноса оружия запроси `weapons` у обоих сейвов. Сверь `sourceSha256`, `donorSha256`, `sha256` и `changes` у `weapon-plan` и `weapon-import`. После записи заново прочитай нужный раздел. Не переноси выводы из энциклопедии на инвентарь, ход заданий или видимость карты. [Подробности](docs/format.ru.md#снаряжение-и-карта)

1. Определи точный путь к пользовательскому слоту PC. Работай с копией в отдельной директории. Сохрани SHA-256 и сравни его с `info`. Пути с пробелами передавай отдельными аргументами процесса. Не используй имя последнего сохранения как доказательство состояния сюжета.
2. Выполни `verify`. Для подбора основы используй `rank DIR TARGET story`, затем `compare SAVE TARGET`. Проверяй `errors`, `extraStory`, `missingStory` и категории. Для заданий используй `missions SAVE CODE`. Для других разделов запрашивай `fields SAVE PREFIX`. Не загружай `originalBase64` в контекст модели.
3. Подготовь небольшой `rdr2-patch/v1` с хешем именно этого файла. Указывай только запрошенные изменения. Не подменяй `sourceSha256`, чтобы применить устаревший патч. ID стопок, оружия и лошадей зависят от сейва. Цели одной миссии задают полный список. Учитывай расхождение галочек в XB36Hazard.
4. Выполни `plan` и проверь каждую запись `changes`. Если список пуст, дополнительный файл обычно не нужен. При ошибке парси stderr как JSON и устраняй причину. Изменение `snapshot` запрещено форматом. Не переписывай перки, предметы, золото или сюжет на основании одного процента Rockstar.
5. Записывай `apply` только в свободный путь. Сравни `sha256` из плана, `apply`, `verify` и хеш файла. Прочитай затронутые поля повторно. Для следующего шага бери новый хеш. Если используется цепочка правок, сохраняй промежуточные файлы отдельно.
6. В отчёте разделяй проверку программы, открытие в стороннем редакторе и реальную проверку в игре. Выведи путь, хеш и ограничения. Не публикуй личные сейвы или JSON. Размещение в профиле — отдельное действие по запросу пользователя.
7. `section-*` предназначен для экспериментов на копиях. Не определяй назначение полей по единственному совпадению. При отсутствии доказательств сохрани данные и отметь неопределённость.

## English

For Emmet’s marker, check `quests SAVE RCAL11` and all four photos via `inventory SAVE`. Use `values.revealEmmet: true` immediately after the conversation. Normally expect `photo` 0 → 2, entry 84 appended to the S000 list and the count increased by one. Verify `emmetListed=true` and unchanged history. Avoid extrapolating this edit to other gunslingers.

For quest research compare `quests SAVE CODE`, `missions SAVE CODE` and `quest-diff BEFORE AFTER`. Never infer completion from `script.state` alone. Experimental `RCAL11` and `RRTL1` transfers require consecutive saves from one playthrough. Match hashes and changes between `quest-plan` and `quest-import`, then use `verify` and `quest-diff` on the result. Check the log, marker and next interaction in game after reloading. Report only file changes until then.

Save commands require Universal Save Editor 1.0.1 x64 installed separately. See [DEPENDENCIES.md](DEPENDENCIES.md). Re-export older documents. When only an ID is available, avoid guessing names or objective requirements.

The 1.2 satchel, map and weapon transfer operations are experimental. Use `addItems` only for `supplies` entries with `canAdd=true`. Use existing IDs in `stacks` otherwise. Only set `revealMap: true` on explicit request for a full reveal. Query `weapons` on both files before transferring. Compare `sourceSha256`, `donorSha256`, `sha256` and `changes` between `weapon-plan` and `weapon-import`. Query the edited section again. Avoid inferring inventory, quest state or map visibility from compendium flags. [Details](docs/format.en.md#equipment-and-map)

1. Resolve the specific PC slot and work on a copy in an isolated directory. Compare an independent file hash to `info`. Pass paths as individual process arguments. The last save caption cannot establish quest state.
2. Run `verify`. For source selection use `rank DIR TARGET story` followed by `compare SAVE TARGET`. Inspect `errors`, `extraStory`, `missingStory` and categories. Query `missions SAVE CODE` or `fields SAVE PREFIX`. Keep `originalBase64` out of the model context.
3. Generate a small `rdr2-patch/v1` bound to this exact digest. Include requested changes only. Never change `sourceSha256` just to reuse a stale patch. Stack, weapon and horse IDs depend on the slot. Mission arrays replace all completed objectives for one mission. Account for the XB36Hazard checkbox discrepancy.
4. Run `plan` and inspect every change. An empty plan usually needs no output. Parse errors from stderr. The format treats `snapshot` as immutable. Avoid inferring perks, ownership, gold medals or quest state from a percentage alone.
5. Run `apply` to a new path only. Compare the plan, apply and verify hashes to an independent file hash. Read the affected fields again. Use the resulting hash for the next operation. Keep intermediate saves separate.
6. Report paths, digests and limits. Distinguish CLI verification, third-party editor checks and actual in-game validation. Keep saves and JSON private. Deploying a slot into a game profile is a separate user-directed action.
7. Use `section-*` only for experiments on copies. A single observed match does not establish a field's semantics. Preserve uncertain values and report the gap.

## Node.js

```js
import {execFileSync} from 'node:child_process';
import {writeFileSync, readFileSync} from 'node:fs';
import {createHash} from 'node:crypto';
import {strict as assert} from 'node:assert';

const [exe, src, patch, dest] = process.argv.slice(2);
const run = (...args) => JSON.parse(execFileSync(exe, args, {
  encoding: 'utf8', windowsHide: true, maxBuffer: 32 * 1024 * 1024
}));
const hash = path => createHash('sha256').update(readFileSync(path)).digest('hex').toUpperCase();
const {sha256, summary} = run('verify', src);
assert.equal(sha256, hash(src));
assert.notEqual(summary.cashCents, null);
const cents = 432109; // Example only / только пример
writeFileSync(patch, JSON.stringify({
  format: 'rdr2-patch/v1', sourceSha256: sha256, values: {cashCents: cents}
}), {flag: 'wx'});
const preview = run('plan', src, patch);
assert.ok(preview.changes.every(c => c.path === 'cashCents' && c.to === cents));
if (preview.changes.length) {
  const result = run('apply', src, patch, dest);
  assert.equal(result.sha256, preview.sha256);
  const check = run('verify', dest);
  assert.equal(check.sha256, hash(dest));
  assert.equal(check.sha256, preview.sha256);
  assert.equal(check.summary.cashCents, cents);
}
assert.equal(hash(src), sha256);
```
