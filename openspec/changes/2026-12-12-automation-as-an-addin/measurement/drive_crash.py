"""A server that dies mid-call, seen through the bridge: what does the client get, and how soon?"""
import json, os, subprocess, threading, time, queue

ROOT = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.join(ROOT, "server", "bin", "Release", "net11.0", "ProtoServer.exe")
BRIDGE = os.path.join(ROOT, "bridge", "bin", "Release", "net11.0", "ProtoBridge.exe")
PIPE = "hexide-proto-crash"
out = queue.Queue()
server = subprocess.Popen([SERVER, "--pipe", PIPE], stderr=subprocess.DEVNULL)
bridge = subprocess.Popen([BRIDGE, "--pipe", PIPE, "--wait", "3"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
threading.Thread(target=lambda: [out.put(json.loads(l)) for l in bridge.stdout], daemon=True).start()

def send(m):
    bridge.stdin.write((json.dumps(m) + "\n").encode()); bridge.stdin.flush()

def answer(i, timeout=20):
    end = time.time() + timeout
    while time.time() < end:
        try: m = out.get(timeout=0.2)
        except queue.Empty: continue
        if m.get("id") == i: return m
    return None

send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "crash", "version": "0"}}})
answer(1); send({"jsonrpc": "2.0", "method": "notifications/initialized"}); time.sleep(2.5)
t = time.time()
send({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {"name": "proto_die", "arguments": {}}})
m = answer(2)
print(f"crash mid-call: {round(time.time() - t, 2)} s, server exit {server.wait(timeout=5)}:", json.dumps(m.get("error") if m else None))
bridge.stdin.close(); bridge.wait(timeout=5)
