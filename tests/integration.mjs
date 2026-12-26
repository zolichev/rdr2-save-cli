import { strict as assert } from 'node:assert';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync, rmSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('../dist/rdr2-save.exe', import.meta.url));
if (!process.argv[2]) throw Error('Pass the path to a PC save with a graded mission and an editable stack.');
const save = resolve(process.argv[2]);
const temp = mkdtempSync(join(tmpdir(), 'rdr2-test-'));
const path = name => join(temp, name);
const raw = readFileSync(save);
let count = 0;
function run(ok, ...args) {
  const r = spawnSync(cli, args, { encoding: 'utf8', windowsHide: true, timeout: 90000, maxBuffer: 8e6 });
  if (r.error) throw r.error;
  assert.equal(r.status, ok ? 0 : 1, args.join(' ') + ' ' + r.stderr);
  count++;
  if (!ok) {
    assert.equal(r.stdout, '');
    assert.ok(JSON.parse(r.stderr).error);
    return;
  }
  assert.equal(r.stderr, '');
  return JSON.parse(r.stdout);
}
const write = (name, obj) => writeFileSync(path(name), JSON.stringify(obj));
try {
  const hash = createHash('sha256').update(raw).digest('hex').toUpperCase();
  assert.equal(run(true, 'verify', save).sha256, hash);
  run(true, 'export', save, path('full.json'));
  const doc = JSON.parse(readFileSync(path('full.json')));
  assert.equal(doc.sourceSha256, hash);
  assert.deepEqual(run(true, 'validate', path('full.json')).changes, []);
  run(true, 'import', path('full.json'), path('same'));
  assert.ok(raw.equals(readFileSync(path('same'))));
  run(false, 'import', path('full.json'), path('same'));
  assert.ok(raw.equals(readFileSync(path('same'))));
  const m = doc.snapshot.missions.find(r => r.editable && r.objectives.length >= 2);
  const stack = Object.keys(doc.values.stacks)[0];
  assert.ok(m && stack);
  const before = doc.values.missions[m.code];
  const goals = before.length ? [] : m.objectives.map(o => o.id);
  const values = {
    title: 'Проверка — test', cashCents: doc.values.cashCents === 123456 ? 123457 : 123456,
    stacks: { [stack]: doc.values.stacks[stack] === 2 ? 3 : 2 },
    missions: { [m.code]: goals }
  };
  const fields = doc.values.fields;
  const edits = {};
  for (const prefix of ['challenges.', 'book.Animal.', 'book.Gang.', 'book.Herb.', 'book.Fish.', 'book.Horse.',
    'book.Weapon.', 'book.Equipment.', 'cards.', 'stats.', 'animals.', 'weapons.', 'player.', 'world.', 'camp.']) {
    const key = Object.keys(fields).find(k => k.startsWith(prefix));
    if (!key) continue;
    edits[key] = typeof fields[key] === 'boolean' ? !fields[key] : fields[key] === 0 ? 1 : 0;
  }
  for (const key of Object.keys(fields)) {
    if (key.startsWith('player.')) edits[key] = fields[key] === 37.5 ? 41 : 37.5;
    if (key.startsWith('horses.') && key.endsWith('.Name')) edits[key] = 'Ива' + Object.keys(edits).length;
    if (key.endsWith('.BondingXp')) edits[key] = 2450;
  }
  values.fields = edits;
  if ('honor' in doc.values) values.honor = doc.values.honor === 1 ? 2 : 1;
  const patch = { format: 'rdr2-patch/v1', sourceSha256: hash, values };
  write('patch', patch);
  const plan = run(true, 'plan', save, path('patch'));
  const applied = run(true, 'apply', save, path('patch'), path('SRDR30001'));
  assert.equal(plan.sha256, applied.sha256);
  assert.notEqual(hash, applied.sha256);
  run(true, 'export', path('SRDR30001'), path('new.json'));
  const updated = JSON.parse(readFileSync(path('new.json')));
  assert.deepEqual(updated.snapshot.completedMissions, doc.snapshot.completedMissions);
  assert.deepEqual(updated.snapshot.encounters, doc.snapshot.encounters);
  assert.equal(updated.snapshot.missions[m.index].medal, goals.length ? 'Gold' : 'Bronze');
  assert.equal(updated.values.stacks[stack], values.stacks[stack]);
  assert.equal(updated.values.title, values.title);
  assert.equal(updated.values.cashCents, values.cashCents);
  assert.equal(updated.values.honor, values.honor);
  for (const [k,v] of Object.entries(edits)) assert.equal(updated.values.fields[k],v,k);
  assert.deepEqual(updated.values.missions[m.code], goals);
  const full = structuredClone(doc);
  Object.assign(full.values, values, {
    fields: { ...doc.values.fields, ...edits },
    stacks: { ...doc.values.stacks, ...values.stacks }, missions: { ...doc.values.missions, ...values.missions }
  });
  write('edited.json', full);
  assert.equal(run(true, 'import', path('edited.json'), path('other')).sha256, applied.sha256);
  write('gold', { ...patch, sourceSha256: applied.sha256, values: { missions: { [m.code]: 'gold' } } });
  run(true, 'apply', path('SRDR30001'), path('gold'), path('gold-save'));
  assert.equal(run(true, 'missions', path('gold-save'), m.code).missions[0].medal, 'Gold');
  assert.equal(run(true, 'compare', save, path('full.json')).score, 0);
  assert.equal(run(true, 'rank', temp, path('full.json'), 'story').matches[0].score, 0);
  run(false, 'apply', path('SRDR30001'), path('patch'), path('reject'));
  for (const bad of [{ cashCents: -1 }, { cashCents: 2.5 }, { typo: true }, { honor: 500 },
    { fields: { 'world.Hour': 24 } }, { fields: { 'challenges.SP_CHAL_HERB_ROOT': 11 } },
    { stacks: { [stack]: 0 } }, { missions: { INVALID: 'gold' } },
    { missions: { [m.code]: [m.objectives[0].id, m.objectives[0].id] } }]) {
    write('bad', { ...patch, values: bad });
    run(false, 'apply', save, path('bad'), path('reject'));
  }
  writeFileSync(path('bad'), JSON.stringify(patch).replace('"values":', '"values":{},"values":'));
  run(false, 'apply', save, path('bad'), path('reject'));
  full.snapshot.summary.title = 'invalid';
  write('bad', full);
  run(false, 'import', path('bad'), path('reject'));
  writeFileSync(path('damaged'), raw.subarray(0, 1000));
  run(false, 'verify', path('damaged'));
  assert.ok(!existsSync(path('reject')));
  assert.ok(raw.equals(readFileSync(save)));
  console.log({ passed: count, mission: m.code, hash, editedFields: Object.keys(edits).length });
} finally {
  rmSync(temp, { recursive: true, force: true });
}
