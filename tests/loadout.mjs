import { strict as assert } from 'node:assert';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtempSync, readFileSync, writeFileSync, rmSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('../dist/rdr2-save.exe', import.meta.url));
if (!process.argv[3]) throw Error('Pass two PC saves. The second must have a supported primary gun absent from the first.');
const save=resolve(process.argv[2]), donor=resolve(process.argv[3]);
const hash=file=>createHash('sha256').update(readFileSync(file)).digest('hex').toUpperCase();
const src=hash(save), other=hash(donor);
const dir=mkdtempSync(join(tmpdir(),'loadout-'));
const path=n=>join(dir,n);
const run=(ok,...args)=>{
  const r=spawnSync(cli,args,{windowsHide:true,encoding:'utf8',maxBuffer:16000000});
  assert.equal(r.status,ok?0:1,args.join(' ')+' '+r.stderr);
  if (!ok) return assert.ok(JSON.parse(r.stderr).error);
  return JSON.parse(r.stdout);
};
const call=(...args)=>run(true,...args);
function patch(file,values){
  writeFileSync(path('patch'),JSON.stringify({format:'rdr2-patch/v1',sourceSha256:hash(file),values}));
  return path('patch');
}
const code=file=>call('sections',file,'CODE').blocks.map(b=>({...b,data:Buffer.from(b.dataBase64,'base64')}));
try {
  assert.equal(call('verify',save).sha256,src);
  assert.equal(call('verify',donor).sha256,other);
  const old=call('supplies',save).supplies;
  const [ammo,food,gold]=['AMMO_','CONSUMABLE_','PROVISION_'].map(prefix=>old.find(x=>x.canAdd&&x.name.startsWith(prefix)).name);
  const additions={[ammo]:2,[food]:3,[gold]:1};
  const item=old.find(x=>!x.canAdd);
  const stack=item.existing[0];
  const qty=stack.quantity===1?2:1;
  const before=code(save);
  const map=call('map',save).layers;
  assert.ok(map.some(x=>x.fullyRevealed<x.cells));
  const form=patch(save,{addItems:additions,revealMap:true,stacks:{[stack.id]:qty}});
  const plan=call('plan',save,form);
  assert.equal(plan.output,null);
  const copy=path('items');
  const result=call('apply',save,form,copy);
  assert.deepEqual(result.changes,plan.changes);
  assert.equal(hash(copy),plan.sha256);
  assert.equal(call('verify',copy).sha256,plan.sha256);
  assert.ok(call('map',copy).layers.every(x=>x.fullyRevealed===65536));
  const after=code(copy);
  for (const [i,b] of before.entries()){
    if (b.type==='00000002' && b.data.length>=65536) {
      assert.deepEqual(after[i].data.subarray(65536),b.data.subarray(65536));
    } else if (!['9C3D1239','0000000C','8CE2CF3F'].includes(b.type)) assert.ok(b.data.equals(after[i].data),b.type);
  }
  const supplies=call('supplies',copy).supplies;
  const get=name=>supplies.find(x=>x.name===name);
  for(const [name,count] of Object.entries(additions)){
    const row=result.changes.find(x=>x.path==='addItems.'+name);
    assert.deepEqual(get(name).existing,[{id:row.id,quantity:count}]);
    assert.equal(get(name).canAdd,false);
  }
  assert.equal(get(item.name).existing[0].quantity,qty);
  assert.equal(call('plan',copy,patch(copy,{revealMap:true})).sha256,plan.sha256);
  for(const values of [{addItems:{}},{addItems:null},{addItems:{[food]:2}},{addItems:{UNKNOWN:1}},
      {addItems:{[item.name]:1}},{revealMap:false},{revealMap:null},{revealMap:1}])
    run(false,'apply',copy,patch(copy,values),path('invalid'));
  for(const n of [0,100,1.5,'1',null]) run(false,'plan',save,patch(save,{addItems:{[food]:n}}));
  assert.ok(!existsSync(path('invalid')));
  console.log('Verified stacks, map, repeat reveal and rejected patches.');

  const target=call('weapons',copy).weapons;
  const gun=call('weapons',donor).weapons.find(w=>w.donorCandidate && w.components>0 && !target.some(r=>r.hash===w.hash));
  assert.ok(gun,'No suitable donor gun.');
  const args=[copy,donor,gun.name], final=path('gun');
  const preview=call('weapon-plan',...args);
  const out=call('weapon-import',...args,final);
  assert.deepEqual(out,{...preview,output:final});
  assert.equal(out.sha256,hash(final));
  assert.equal(out.donorSha256,other);
  assert.equal(out.sourceSha256,hash(copy));
  assert.equal(call('verify',final).sha256,out.sha256);
  const guns=call('weapons',final).weapons;
  assert.deepEqual(guns.slice(0,-1),target);
  assert.deepEqual(guns.at(-1),{...gun,id:out.changes[0].id});
  assert.deepEqual(call('supplies',final).supplies,supplies);
  run(false,'weapon-import',final,donor,gun.name,path('duplicate'));
  assert.ok(!existsSync(path('duplicate')));
  run(false,'weapon-plan',copy,donor,'UNKNOWN');
  run(false,'weapon-import',...args,final);
  call('export',final,path('full'));
  assert.equal(call('validate',path('full')).sha256,out.sha256);
  assert.equal(hash(save),src);
  assert.equal(hash(donor),other);
  console.log('Verified',gun.name,'with',gun.components,'components, full JSON and unchanged input files.');
} finally {
  rmSync(dir,{recursive:true,force:true});
}
