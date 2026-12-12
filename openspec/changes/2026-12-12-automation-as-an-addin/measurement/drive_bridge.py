"""Plays an MCP client against the prototype bridge, to check its mechanics before a real client is used."""
import json, subprocess, sys, threading, time, queue, os

ROOT = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.join(ROOT, "server", "bin", "Release", "net11.0", "ProtoServer.exe")
BRIDGE = os.path.join(ROOT, "bridge", "bin", "Release", "net11.0", "ProtoBridge.exe")
PIPE = "hexide-proto-drive"
out = queue.Queue()

def start_server(extra=False):
    args = [SERVER, "--pipe", PIPE] + (["--extra"] if extra else [])
    return subprocess.Popen(args, stderr=subprocess.DEVNULL)

bridge = subprocess.Popen([BRIDGE, "--pipe", PIPE, "--wait", "3", "--log", os.path.join(ROOT, "drive-bridge.log")],
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE)
threading.Thread(target=lambda: [out.put(json.loads(l)) for l in bridge.stdout], daemon=True).start()
ids = iter(range(1, 1000))

def send(method, params=None, notify=False):
    m = {"jsonrpc": "2.0", "method": method}
    if params is not None: m["params"] = params
    if not notify: m["id"] = next(ids)
    bridge.stdin.write((json.dumps(m) + "\n").encode()); bridge.stdin.flush()
    return m.get("id")

def wait_for(pred, timeout=15):
    end = time.time() + timeout
    seen = []
    while time.time() < end:
        try: m = out.get(timeout=0.2)
        except queue.Empty: continue
        seen.append(m)
        if pred(m): return m, seen
    return None, seen

def call(method, params=None, timeout=15):
    i = send(method, params)
    t = time.time()
    m, seen = wait_for(lambda m: m.get("id") == i, timeout)
    return m, round(time.time() - t, 2), [s.get("method") for s in seen if s.get("method")]

def show(label, r):
    m, secs, notes = r
    body = m.get("error", {}).get("message") if m and "error" in m else (json.dumps(m.get("result"))[:140] if m else "NO ANSWER")
    print(f"{label}: {secs}s {body}" + (f" notes={notes}" if notes else ""))

show("1 initialize, no server", call("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "drive", "version": "0"}}))
send("notifications/initialized", notify=True)
show("2 tools/list, no server", call("tools/list"))
show("3 tools/call, no server", call("tools/call", {"name": "proto_pid", "arguments": {}}))
s1 = start_server()
m, seen = wait_for(lambda m: m.get("method") == "notifications/tools/list_changed", 10)
print("4 list_changed after server start:", bool(m))
r = call("tools/list"); print("5 tools after start:", [t["name"] for t in r[0]["result"]["tools"]])
show("6 call proto_pid", call("tools/call", {"name": "proto_pid", "arguments": {}}))
s1.kill(); s1.wait(); time.sleep(0.3)
for k in range(3):
    show(f"7.{k+1} call while down", call("tools/call", {"name": "proto_pid", "arguments": {}}))
s2 = start_server(extra=True)
m, seen = wait_for(lambda m: m.get("method") == "notifications/tools/list_changed", 10)
print("8 list_changed after restart with --extra:", bool(m))
r = call("tools/list"); print("9 tools after restart:", [t["name"] for t in r[0]["result"]["tools"]])
show("10 call proto_added", call("tools/call", {"name": "proto_added", "arguments": {}}))
show("11 call proto_pid", call("tools/call", {"name": "proto_pid", "arguments": {}}))
s2.kill(); bridge.stdin.close(); bridge.wait(timeout=5)
