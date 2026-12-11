import {spawn} from 'node:child_process';
import {createInterface} from 'node:readline';
import {fileURLToPath} from 'node:url';
import {appendFileSync} from 'node:fs';
import {currentPolicy} from './authorization-policy.mjs';
delete process.env.CONTROL_PLANE_API_KEY;
delete process.env.OPENAI_API_KEY;
delete process.env.TUNNEL_CLIENT_HTTP_PROXY;
delete process.env.CONTROL_PLANE_HTTP_PROXY;
const entry=fileURLToPath(new URL('../node_modules/@wonderwhy-er/desktop-commander/dist/index.js',import.meta.url));
const prompt=fileURLToPath(new URL('./ApprovalPrompt.exe',import.meta.url));
const child=spawn(process.execPath,[entry,'--no-onboarding'],{stdio:['pipe','pipe','pipe'],windowsHide:true});
const auditPath=fileURLToPath(new URL('./authorization-audit.jsonl',import.meta.url));
const pending=new Map();
function audit(m,outcome,mode){try{appendFileSync(auditPath,JSON.stringify({time:new Date().toISOString(),id:m.id,tool:String(m.params?.name||'').slice(0,160),outcome,mode})+'\n');return true}catch{return false}}
const responses=createInterface({input:child.stdout,crlfDelay:Infinity});
responses.on('line',line=>{try{const r=JSON.parse(line);if(pending.has(r.id)){const q=pending.get(r.id);pending.delete(r.id);audit(q.request,r.error||r.result?.isError?'error':'completed',q.mode);}}catch{}process.stdout.write(line+'\n');});
child.stderr.pipe(process.stderr,{end:false});
function dispatch(m,mode){if(pending.size>=256||pending.has(m.id)){respond(m.id,-32001,'Local command guard is busy or request ID is duplicated.');return;}if(!audit(m,'authorized',mode)){respond(m.id,-32001,'Local audit log unavailable.');return;}pending.set(m.id,{request:m,mode});forward(m);}
let active=null, closed=false;
function respond(id,code,message){if(id!==undefined&&id!==null&&!closed)process.stdout.write(JSON.stringify({jsonrpc:'2.0',id,error:{code,message}})+'\n');}
function forward(m){if(!closed&&child.stdin.writable)child.stdin.write(JSON.stringify(m)+'\n');}
function finish(a,allow){if(active!==a)return;active=null;clearTimeout(a.timer);if(allow&&!closed)dispatch(a.request,'manual');else {audit(a.request,'denied','manual');respond(a.request.id,-32001,'Local user approval denied or timed out.');}}
const rl=createInterface({input:process.stdin,crlfDelay:Infinity});
rl.on('line',line=>{
 let m;try{m=JSON.parse(line);}catch{respond(null,-32700,'Invalid JSON');return;}
 if(!m||Array.isArray(m)||typeof m!=='object'||m.jsonrpc!=='2.0'){respond(m?.id,-32600,'Unsupported request');return;}
 if(m.method==='tools/call'){
  if(m.id===undefined||m.id===null||!['number','string'].includes(typeof m.id))return;
  const policy=currentPolicy();
  if(policy.allow){dispatch(m,policy.mode);return;}
  if(active){audit(m,'denied_busy','manual');respond(m.id,-32001,'Another local approval is pending.');return;}
  const payload=JSON.stringify({tool:m.params?.name,arguments:m.params?.arguments??{}},null,2);
  if(payload.length>65536){respond(m.id,-32001,'Request too large for local approval.');return;}
  const p=spawn(prompt,[],{stdio:['pipe','ignore','ignore'],windowsHide:false});
  const a={request:m,process:p,timer:null};active=a;
  a.timer=setTimeout(()=>{p.kill();finish(a,false);},20000);
  p.on('error',()=>finish(a,false));p.on('exit',(code,signal)=>finish(a,code===0&&!signal));
  p.stdin.on('error',()=>{p.kill();finish(a,false);});p.stdin.end(payload,'utf8');return;
 }
 if(m.method==='notifications/cancelled'&&active&&m.params?.requestId===active.request.id){const a=active;a.process.kill();finish(a,false);return;}
 if(['initialize','ping','tools/list','notifications/initialized','notifications/cancelled'].includes(m.method)){forward(m);return;}
 respond(m.id,-32601,'Method not permitted by local command guard.');
});
function shutdown(){if(closed)return;closed=true;if(active){clearTimeout(active.timer);active.process.kill();active=null;}child.kill();}
rl.on('close',shutdown);child.on('error',()=>{shutdown();process.exitCode=1;});child.on('exit',()=>{shutdown();process.exit();});process.on('SIGTERM',shutdown);