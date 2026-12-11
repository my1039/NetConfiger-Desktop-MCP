import fs from 'node:fs';
import path from 'node:path';
export const policyPath=path.join(process.env.LOCALAPPDATA||'', 'OpenAI-Local-Desktop-MCP','authorization-mode.txt');
export function parsePolicy(raw,now=Math.floor(Date.now()/1000)){
 if(raw==='always')return {mode:'always',allow:true};
 if(/^until:[0-9]{1,12}$/.test(raw)){const until=Number(raw.slice(6));if(Number.isSafeInteger(until)&&until>now&&until<=now+28800)return {mode:'temporary',allow:true,until};}
 return {mode:'ask',allow:false};
}
export function currentPolicy(){try{if(!process.env.LOCALAPPDATA)return {mode:'ask',allow:false};return parsePolicy(fs.readFileSync(policyPath,'utf8').trim());}catch{return {mode:'ask',allow:false};}}