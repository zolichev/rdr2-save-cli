import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
const cli = fileURLToPath(new URL('../dist/rdr2-save.exe', import.meta.url));
const call = (...args) => JSON.parse(execFileSync(cli,args,{encoding:'utf8', windowsHide:true,maxBuffer:16000000}));
const temp=mkdtempSync(join(tmpdir(),'sections-'));
const save=resolve(process.argv[2]);
try {
  const {sha256,sections}=call('sections',save);
  for (const {name} of sections) {
    const file=join(temp,name+'.json'), copy=join(temp,name);
    const model=call('sections',save,name);
    assert.ok(model.blocks.length);
    const {count}=call('section-export',save,name,file);
    assert.equal(call('section-import',save,file,copy).sha256,sha256);
    assert.ok(readFileSync(save).equals(readFileSync(copy)));
    console.log(name,count);
    if (name==='S000') {
      const doc=JSON.parse(readFileSync(file));
      const key=Object.keys(doc.values).find(k=>k.includes('/7A51A424/') && k.endsWith('/42E9EFB0/i32'));
      if (key) {
        doc.values[key]=1-doc.values[key];
        const modified=join(temp,'changed');
        writeFileSync(file,JSON.stringify(doc));
        const first=call('section-plan',save,file);
        assert.equal(first.changes.length,1);
        assert.equal(call('section-import',save,file,modified).sha256,first.sha256);
        assert.equal(call('verify',modified).sha256,first.sha256);
      }
    }
  }
} finally { rmSync(temp,{recursive:true,force:true}); }
