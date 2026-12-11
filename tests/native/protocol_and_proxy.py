"""Isolated MCP stdio handshake and loopback-only SOCKS5 bridge fixture."""
import json, os, socket, subprocess, sys, threading
from pathlib import Path

engine = str(Path(sys.argv[1]).resolve())
engine_cmd = [engine] if engine.lower().endswith(".exe") else ["dotnet", engine]
p = subprocess.Popen(engine_cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8")
try:
    def send(msg):
        p.stdin.write(json.dumps(msg)+"\n")
        p.stdin.flush()
    def rpc(id, method, params=None):
        send({"jsonrpc":"2.0","id":id,"method":method,"params":params or {}})
        res = json.loads(p.stdout.readline())
        assert res["id"] == id and "error" not in res, res
        return res["result"]
    init=rpc(1,"initialize",{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"native-test","version":"1"}})
    assert init.get("serverInfo"), init
    send({"jsonrpc":"2.0","method":"notifications/initialized"})
    names={t["name"] for t in rpc(2,"tools/list")["tools"]}
    expected=set("read_file read_bytes write_file edit_block list_directory get_file_info create_directory move_file search_files start_process read_process_output interact_with_process list_sessions force_terminate release_session".split())
    assert names==expected,(names,expected)
    print("MCP_HANDSHAKE_AND_15_SCHEMAS_PASS",flush=True)
finally:
    p.stdin.close()
    try: p.wait(timeout=5)
    except subprocess.TimeoutExpired: p.kill();p.wait()

def read_exact(sock,n):
    out=b""
    while len(out)<n:
        b=sock.recv(n-len(out))
        if not b: raise EOFError()
        out+=b
    return out
def header(sock):
    b=b""
    while not b.endswith(b"\r\n\r\n"):
        b+=read_exact(sock,1)
        if len(b)>16384:raise ValueError("header too long")
    return b
listener=socket.socket()
listener.bind(("127.0.0.1",0));listener.listen(1);listener.settimeout(10)
errors=[]
def fake_socks():
    try:
        c,_=listener.accept()
        with c:
            c.settimeout(5)
            assert read_exact(c,3)==b"\x05\x01\x02"
            c.sendall(b"\x05\x02")
            assert read_exact(c,2)==b"\x01\x04"
            assert read_exact(c,4)==b"test"
            assert read_exact(c,1)==b"\x04"
            assert read_exact(c,4)==b"pass"
            c.sendall(b"\x01\x00")
            assert read_exact(c,4)==b"\x05\x01\x00\x03"
            n=read_exact(c,1)[0]
            assert read_exact(c,n)==b"example.invalid"
            assert read_exact(c,2)==b"\x01\xbb"
            c.sendall(b"\x05\x00\x00\x01\x7f\x00\x00\x01\x00\x00")
            c.sendall(read_exact(c,4))
    except Exception as e: errors.append(repr(e))
worker=threading.Thread(target=fake_socks,daemon=True);worker.start()
env=os.environ.copy();env["LOCAL_MCP_SOCKS_URL"]="socks5://test:pass@127.0.0.1:"+str(listener.getsockname()[1]);env["LOCAL_MCP_BRIDGE_TOKEN"]="fixture-token-only"
p=subprocess.Popen(engine_cmd + ["--socks-bridge"],env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True)
try:
    ready=p.stdout.readline().strip()
    assert ready.startswith("READY "),ready
    port=int(ready.split()[1])
    with socket.create_connection(("127.0.0.1",port),timeout=5) as c:
        c.sendall(b"CONNECT example.invalid:443 HTTP/1.1\r\nHost: example.invalid:443\r\n\r\n")
        assert b"407" in header(c)
    import base64
    auth=base64.b64encode(b"localmcp:fixture-token-only")
    with socket.create_connection(("127.0.0.1",port),timeout=5) as c:
        c.sendall(b"CONNECT example.invalid:443 HTTP/1.1\r\nProxy-Authorization: Basic "+auth+b"\r\n\r\n")
        assert b"200" in header(c)
        c.sendall(b"ping")
        assert read_exact(c,4)==b"ping"
    worker.join(8)
    assert not worker.is_alive() and not errors,errors
    print("SOCKS5_AUTH_REMOTE_DNS_RELAY_PASS",flush=True)
finally:
    p.stdin.close()
    try:p.wait(timeout=5)
    except subprocess.TimeoutExpired:p.kill();p.wait()
    listener.close()
