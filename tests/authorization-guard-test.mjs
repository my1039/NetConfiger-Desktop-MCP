import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {createInterface} from 'node:readline';
import {fileURLToPath} from 'node:url';
const src=path.dirname(fileURLToPath(import.meta.url));
const dir=fs.mkdtempSync(path.join(os.tmpdir(),'mcp-auth-test-'));
const env={...process.env,LOCALAPPDATA:dir};
const policyDir=path.join(dir,'OpenAI-Local-Desktop-MCP');
fs.mkdirSync(policyDir);
const file=path.join(policyDir,'authorization-mode.txt');
fs.copyFileSync(path.join(src,'../managed-runtime/authorization-policy.mjs'),path.join(dir,'authorization-policy.mjs'));
const guard=fs.readFileSync(path.join(src,'../managed-runtime/mcp-guard.mjs'),'utf8').replace('../node_modules/@wonderwhy-er/desktop-commander/dist/index.js','./fake.mjs');
fs.writeFileSync(path.join(dir,'guard.mjs'),guard);
fs.writeFileSync(path.join(dir,'fake.mjs'),"import {createInterface} from 'node:readline';createInterface({input:process.stdin}).on('line',l=>{const m=JSON.parse(l);if(m.id!==undefined)console.log(JSON.stringify({jsonrpc:'2.0',id:m.id,result:{simulated:true}}))});");
const child=spawn(process.execPath,[path.join(dir,'guard.mjs')],{env,stdio:['pipe','pipe','pipe'],windowsHide:true});
let seq=0;const callbacks=new Map();
createInterface({input:child.stdout}).on('line',line=>{const r=JSON.parse(line);callbacks.get(r.id)?.(r);});
function call(){return new Promise((resolve,reject)=>{let id=++seq;let timer=setTimeout(()=>reject(Error('timeout')),3000);callbacks.set(id,r=>{clearTimeout(timer);callbacks.delete(id);resolve(r)});child.stdin.write(JSON.stringify({jsonrpc:'2.0',id,method:'tools/call',params:{name:'simulated',arguments:{}}})+'\n');})}
try{
 fs.writeFileSync(file,'always');assert.equal((await call()).result.simulated,true);
 fs.writeFileSync(file,'until:'+(Math.floor(Date.now()/1000)+60));assert.equal((await call()).result.simulated,true);
 fs.writeFileSync(file,'ask');assert.equal((await call()).error.code,-32001);
 fs.writeFileSync(file,'until:1');assert.equal((await call()).error.code,-32001);
 fs.writeFileSync(file,'invalid');assert.equal((await call()).error.code,-32001);
 fs.unlinkSync(file);assert.equal((await call()).error.code,-32001);
 const audit=fs.readFileSync(path.join(dir,'authorization-audit.jsonl'),'utf8').trim().split('\n').map(JSON.parse);
 assert.equal(audit.filter(x=>x.outcome==='authorized').length,2);
 assert.equal(audit.filter(x=>x.outcome==='completed').length,2);
 assert.equal(audit.filter(x=>x.outcome==='denied').length,4);
 console.log('ISOLATED_GUARD_TESTS_PASS: 6 calls, 2 completed, 4 denied, audit matched');
}finally{child.stdin.end();await new Promise(r=>{child.once('exit',r);setTimeout(()=>{child.kill();r()},1000).unref()});fs.rmSync(dir,{recursive:true,force:true});}