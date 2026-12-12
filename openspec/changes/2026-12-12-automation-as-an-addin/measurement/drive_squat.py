"""Run after another user account has started `ProtoServer --pipe <name> --squat` (see README). Asks a bridge for
proto_pid on that name, then tries to start this user's server on the same name with --first."""
import json, os, subprocess, sys, time

ROOT = os.path.dirname(os.path.abspath(__file__))
EXE = ".exe" if os.name == "nt" else ""
SERVER = os.path.join(ROOT, "server", "bin", "Release", "net11.0", "ProtoServer" + EXE)
BRIDGE = os.path.join(ROOT, "bridge", "bin", "Release", "net11.0", "ProtoBridge" + EXE)
PIPE = sys.argv[1] if len(sys.argv) > 1 else "hexide-proto-squat"

b = subprocess.Popen([BRIDGE, "--pipe", PIPE, "--wait", "4", "--session", "squat-test"],
                     stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
b.stdin.write(json.dumps({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {
    "protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "squat", "version": "0"}}}) + "\n")
b.stdin.write(json.dumps({"jsonrpc": "2.0", "method": "notifications/initialized"}) + "\n")
b.stdin.flush()
time.sleep(2)
b.stdin.write(json.dumps({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {"name": "proto_pid", "arguments": {}}}) + "\n")
b.stdin.flush()
for line in b.stdout:
    m = json.loads(line)
    if m.get("id") == 2:
        print("bridge call:", json.dumps(m.get("error") or m.get("result"))[:400])
        break
b.stdin.close(); b.wait(timeout=10)

s = subprocess.Popen([SERVER, "--pipe", PIPE, "--first"], stderr=subprocess.PIPE, stdout=subprocess.DEVNULL, text=True)
time.sleep(2)
if s.poll() is None:
    print("own server with --first: running (the name was NOT refused)")
    s.kill()
else:
    print(f"own server with --first: exited {s.returncode}:", s.stderr.read().strip().splitlines()[-1][:300])
