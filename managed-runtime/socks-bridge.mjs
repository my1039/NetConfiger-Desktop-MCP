import net from 'node:net';
import http from 'node:http';
import crypto from 'node:crypto';
const upstream=new URL(process.env.LOCAL_MCP_SOCKS_URL||'');
const token=process.env.LOCAL_MCP_BRIDGE_TOKEN||'';
delete process.env.LOCAL_MCP_SOCKS_URL;delete process.env.LOCAL_MCP_BRIDGE_TOKEN;
delete process.env.CONTROL_PLANE_API_KEY;delete process.env.OPENAI_API_KEY;
if(!['socks5:','socks5h:'].includes(upstream.protocol)||!upstream.port||!token)throw Error('Invalid bridge config');
const username=Buffer.from(decodeURIComponent(upstream.username)),password=Buffer.from(decodeURIComponent(upstream.password));
if(username.length>255||password.length>255||(!username.length&&password.length))throw Error('Invalid SOCKS credential length');
const auth='Basic '+Buffer.from('localmcp:'+token).toString('base64');
const sockets=new Set();
function track(s){sockets.add(s);s.on('close',()=>sockets.delete(s));s.on('error',()=>{});return s}
function readExact(s,n){return new Promise((ok,no)=>{
 function clean(){s.off('readable',ready);s.off('error',fail);s.off('end',ended);s.off('close',ended)}
 function fail(e){clean();no(e)}function ended(){fail(Error('SOCKS closed'))}
 function ready(){const b=s.read(n);if(b!==null){clean();ok(b)}}
 s.on('readable',ready);s.once('error',fail);s.once('end',ended);s.once('close',ended);ready();
})}
async function connect(host,port){
 const h=upstream.hostname.replace(/^\[|\]$/g,'');
 const s=track(net.createConnection({host:h,port:Number(upstream.port)}));s.pause();
 const timeout=setTimeout(()=>s.destroy(Error('SOCKS timeout')),8000);
 try{
 await new Promise((ok,no)=>{s.once('connect',ok);s.once('error',no);});
 s.write(Buffer.from([5,1,username.length?2:0]));
 let reply=await readExact(s,2);if(reply[0]!==5||reply[1]!== (username.length?2:0))throw Error('SOCKS method rejected');
 if(username.length){s.write(Buffer.concat([Buffer.from([1,username.length]),username,Buffer.from([password.length]),password]));reply=await readExact(s,2);if(reply[0]!==1||reply[1]!==0)throw Error('SOCKS auth rejected')}
 const domain=Buffer.from(host,'ascii');if(!domain.length||domain.length>255||!/^[a-zA-Z0-9.:-]+$/.test(host))throw Error('Bad target');
 // Domain form delegates destination resolution to the SOCKS server.
 s.write(Buffer.concat([Buffer.from([5,1,0,3,domain.length]),domain,Buffer.from([port>>8,port&255])]));
 reply=await readExact(s,4);if(reply[0]!==5||reply[1]!==0||reply[2]!==0)throw Error('SOCKS connect rejected');
 const n=reply[3]===1?4:reply[3]===4?16:reply[3]===3?(await readExact(s,1))[0]:-1;if(n<0)throw Error('Bad SOCKS address');
 await readExact(s,n+2);return s;
 }catch(e){s.destroy();throw e}finally{clearTimeout(timeout)}
}
const server=http.createServer((req,res)=>{res.writeHead(405);res.end()});
server.on('connection',track);
server.on('connect',async(req,client,head)=>{
 const supplied=Buffer.from(req.headers['proxy-authorization']||'');const expected=Buffer.from(auth);
 if(supplied.length!==expected.length||!crypto.timingSafeEqual(supplied,expected)){client.end('HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm="LocalMCP"\r\nConnection: close\r\n\r\n');return}
 if(sockets.size>128){client.end('HTTP/1.1 503 Busy\r\n\r\n');return}
 let remote;
 try{
 const target=new URL('http://'+req.url);const host=target.hostname.replace(/^\[|\]$/g,'');const port=Number(target.port||80);
 if(target.username||target.password||target.pathname!=='/'||target.search||target.hash||port<1||port>65535)throw Error('Invalid target');
 remote=await connect(host,port);if(client.destroyed){remote.destroy();return}
 client.write('HTTP/1.1 200 Connection Established\r\n\r\n');if(head.length)remote.write(head);
 client.on('close',()=>remote.destroy());remote.on('close',()=>client.destroy());client.pipe(remote);remote.pipe(client);remote.resume();
 }catch{if(remote)remote.destroy();client.end('HTTP/1.1 502 Bad Gateway\r\nConnection: close\r\n\r\n')}
});
server.on('clientError',(_,socket)=>socket.destroy());
server.listen(0,'127.0.0.1',()=>console.log('READY '+server.address().port));
function stop(){for(const s of sockets)s.destroy();server.close(()=>process.exit(0));}
process.on('SIGTERM',stop);process.stdin.on('end',stop);process.stdin.resume();