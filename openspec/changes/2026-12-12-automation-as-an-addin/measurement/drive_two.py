"""Two servers on one pipe name: which one does a client reach? Usage: drive_two.py [server flags for both, e.g. --first]
Starts server A, then server B with the same name and flags, then opens six fresh bridges and asks each for proto_pid."""
import json, os, subprocess, sys, time

ROOT = os.path.dirname(os.path.abspath(__file__))
EXE = ".exe" if os.name == "nt" else ""
SERVER = os.path.join(ROOT, "server", "bin", "Release", "net11.0", "ProtoServer" + EXE)
BRIDGE = os.path.join(ROOT, "bridge", "bin", "Release", "net11.0", "ProtoBridge" + EXE)
PIPE = os.environ.get("PROTO_PIPE", "hexide-proto-two")
flags = sys.argv[1:]

def start(label):
    p = subprocess.Popen([SERVER, "--pipe", PIPE] + flags, stderr=subprocess.PIPE, stdout=subprocess.DEVNULL, text=True)
    time.sleep(2)
    state = f"exited {p.returncode}" if p.poll() is not None else "running"
    err = p.stderr.read() if p.poll() is not None else ""
    print(f"server {label}: pid {p.pid}, {state} {err.strip()[-200:]}")
    return p

def ask():
    b = subprocess.Popen([BRIDGE, "--pipe", PIPE, "--wait", "3"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
    b.stdin.write(json.dumps({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {
        "protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "two", "version": "0"}}}) + "\n")
    b.stdin.write(json.dumps({"jsonrpc": "2.0", "method": "notifications/initialized"}) + "\n")
    b.stdin.flush()
    time.sleep(1.5)
    b.stdin.write(json.dumps({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {"name": "proto_pid", "arguments": {}}}) + "\n")
    b.stdin.flush()
    answer = None
    for line in b.stdout:
        m = json.loads(line)
        if m.get("id") == 2:
            answer = m
            break
    b.stdin.close(); b.wait(timeout=10)
    if answer and "result" in answer:
        return answer["result"]["content"][0]["text"].split(",")[0]
    return "error: " + json.dumps(answer.get("error") if answer else None)

a = start("A")
b = start("B")
for i in range(6):
    print(f"client {i + 1}: {ask()}")
for p in (a, b):
    if p.poll() is None:
        p.kill()
