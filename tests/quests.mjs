import { strict as assert } from 'node:assert';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('../dist/rdr2-save.exe', import.meta.url));
const [, , before, after, code, inspected] = process.argv;
if (!after || !['RCAL11','RRTL1'].includes(code)) throw Error('Expected BEFORE AFTER RCAL11|RRTL1');
const a=resolve(before), b=resolve(after);
const digest=file=>createHash('sha256').update(readFileSync(file)).digest('hex').toUpperCase();
const src=digest(a), donor=digest(b);
const dir=mkdtempSync(join(tmpdir(),'quest-'));
const copy=join(dir,'copy'), invalid=join(dir,'invalid');
const run=(ok,...args)=>{
  const r=spawnSync(cli,args,{windowsHide:true,encoding:'utf8',maxBuffer:16000000});
  assert.equal(r.status,ok?0:1,args.join(' ')+' '+r.stderr);
  if (!ok) return assert.ok(JSON.parse(r.stderr).error);
  return JSON.parse(r.stdout);
};
const call=(...args)=>run(true,...args);
try {
  assert.equal(call('verify',a).sha256,src);
  assert.equal(call('verify',b).sha256,donor);
  const old=call('quests',a,code).quests[0], next=call('quests',b,code).quests[0];
  assert.ok(old.script.state===1 || code==='RCAL11' && old.script.state===0);
  assert.deepEqual(old.history,[]);
  assert.equal(next.script.state,5);
  assert.equal(next.history.length,1);
  assert.equal(next.history[0].resultCode,3);
  assert.ok(call('quests',a,'Stranger').quests.some(q=>q.code===code));
  assert.deepEqual(call('quests',a,old.hash).quests,[old]);
  assert.deepEqual(call('quest-diff',a,b).changed.find(q=>q.code===code),{code,from:old,to:next});
  const preview=call('quest-plan',a,b,code);
  assert.equal(preview.sourceSha256,src);
  assert.equal(preview.donorSha256,donor);
  assert.equal(preview.output,null);
  assert.equal(preview.experimental,true);
  const written=call('quest-import',a,b,code,copy);
  assert.deepEqual(written,{...preview,output:copy});
  assert.equal(digest(copy),preview.sha256);
  assert.equal(call('verify',copy).sha256,preview.sha256);
  const diff=call('quest-diff',a,copy);
  assert.deepEqual(diff.changed,[{code,from:old,to:next}]);
  assert.deepEqual(diff.onlySource,[]);
  assert.deepEqual(diff.onlyTarget,[]);
  const inv=file=>call('inventory',file).items;
  const previous=inv(a), current=inv(copy);
  assert.deepEqual(current.slice(0,previous.length),previous);
  assert.deepEqual(current.slice(previous.length).map(x=>x.name),
    code==='RCAL11'?[1,2,3,5].map(i=>'DOCUMENT_GUNSLINGER_'+i+'_NOTE'):[]);
  assert.deepEqual(call('weapons',copy).weapons,call('weapons',a).weapons);
  const doc=file=>{
    const out=join(dir,digest(file)+'.json');
    call('export',file,out);
    return JSON.parse(readFileSync(out));
  };
  const initial=doc(a), edited=doc(copy);
  assert.deepEqual(edited.values,initial.values);
  assert.deepEqual(edited.snapshot.missions.slice(0,-1),initial.snapshot.missions);
  assert.equal(edited.snapshot.missions.at(-1).code,code);
  assert.deepEqual(edited.snapshot.encounters,initial.snapshot.encounters);
  assert.equal(call('validate',join(dir,digest(copy)+'.json')).sha256,preview.sha256);
  if (inspected) {
    assert.equal(code,'RCAL11');
    const c=resolve(inspected), cHash=digest(c), photo=join(dir,'photo');
    const read=call('quests',c,code).quests[0];
    assert.deepEqual(read,{...next,observed:{...next.observed,photo:2}});
    assert.equal(next.observed.photo,0);
    const plan=call('quest-plan',b,c,code);
    assert.deepEqual(plan.changes,[{path:'quests.RCAL11.observed.photo',from:0,to:2}]);
    assert.deepEqual(call('quest-import',b,c,code,photo),{...plan,output:photo});
    assert.equal(call('verify',photo).sha256,plan.sha256);
    assert.deepEqual(call('quest-diff',b,photo).changed,[{code,from:next,to:read}]);
    assert.deepEqual(inv(photo),inv(b));
    assert.deepEqual(doc(photo).snapshot,doc(b).snapshot);
    assert.equal(call('quest-plan',copy,c,code).sha256,call('quest-plan',a,c,code).sha256);
    run(false,'quest-import',photo,c,code,invalid);
    run(false,'quest-import',c,b,code,invalid);
    assert.equal(digest(c),cHash);
  }
  run(false,'quest-import',a,b,code,copy);
  for(const args of [[b,a,code],[a,a,code],[copy,b,code],[a,b,'ODR4']])
    run(false,'quest-import',...args,invalid);
  assert.ok(!existsSync(invalid));
  assert.equal(digest(copy),preview.sha256);
  assert.equal(digest(a),src);
  assert.equal(digest(b),donor);
  console.log(code,preview.sha256,'passed');
} finally { rmSync(dir,{recursive:true,force:true}); }
