"""#3658 transport measurement: one real Claude Code process, several turns, while the server stops and restarts between
turns. Run once with transport 'pipe' (the stdio bridge) and once with 'http' (stateless loopback HTTP, as today)."""
import json, os, subprocess, sys, threading, time, queue

ROOT = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.join(ROOT, "server", "bin", "Release", "net11.0", "ProtoServer.exe")
BRIDGE = os.path.join(ROOT, "bridge", "bin", "Release", "net11.0", "ProtoBridge.exe").replace("\\", "/")
PNG = sys.argv[2] if len(sys.argv) > 2 else None
transport = sys.argv[1]
PIPE, PORT = "hexide-proto-cc", "5179"
log = open(os.path.join(ROOT, f"cc-{transport}.log"), "w", encoding="utf-8")

def note(s):
    line = f"{time.strftime('%H:%M:%S')} {s}"
    print(line); log.write(line + "\n"); log.flush()

config = {"mcpServers": {"proto": (
    {"type": "stdio", "command": BRIDGE,
     "args": ["--pipe", PIPE, "--wait", "5", "--log", os.path.join(ROOT, "cc-bridge.log").replace("\\", "/")]}
    if transport == "pipe" else {"type": "http", "url": f"http://localhost:{PORT}/mcp"})}}
cfg = os.path.join(ROOT, f"cc-{transport}.json")
json.dump(config, open(cfg, "w"))

server = None
def start(extra=False):
    global server
    args = [SERVER] + (["--pipe", PIPE] if transport == "pipe" else ["--http", PORT]) + (["--extra"] if extra else [])
    if PNG: args += ["--png", PNG]
    server = subprocess.Popen(args, stderr=subprocess.DEVNULL, stdout=subprocess.DEVNULL)
    note(f"== server started pid {server.pid} extra={extra}")
def stop():
    server.kill(); server.wait(); note(f"== server {server.pid} stopped")

tools = "mcp__proto__proto_pid mcp__proto__proto_big mcp__proto__proto_added"
claude = subprocess.Popen(
    ["claude", "-p", "--model", "haiku", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
     "--mcp-config", cfg, "--strict-mcp-config", "--allowedTools", tools,
     "--disallowedTools", "Bash Edit Write Read Glob Grep WebFetch WebSearch Task Agent"],
    stdin=subprocess.PIPE, stdout=subprocess.PIPE, cwd=ROOT, text=True, encoding="utf-8")
events = queue.Queue()
threading.Thread(target=lambda: [events.put(json.loads(l)) for l in claude.stdout if l.strip()], daemon=True).start()

def turn(text, timeout=240):
    note(f">> {text}")
    claude.stdin.write(json.dumps({"type": "user", "message": {"role": "user", "content": text}}) + "\n"); claude.stdin.flush()
    end = time.time() + timeout
    while time.time() < end:
        try: e = events.get(timeout=1)
        except queue.Empty: continue
        t = e.get("type")
        if t == "system" and e.get("subtype") == "init":
            note(f"   init: mcp={e.get('mcp_servers')} proto tools={[x for x in e.get('tools', []) if 'proto' in x]}")
        elif t == "assistant":
            for c in e["message"]["content"]:
                if c["type"] == "tool_use": note(f"   tool_use {c['name']}")
                elif c["type"] == "text": note(f"   says: {c['text'][:400]!r}")
        elif t == "user":
            for c in e["message"].get("content", []):
                if isinstance(c, dict) and c.get("type") == "tool_result":
                    body = c.get("content")
                    kinds = [x.get("type") for x in body] if isinstance(body, list) else ["text"]
                    text = json.dumps(body)[:200]
                    note(f"   tool_result error={c.get('is_error', False)} kinds={kinds} {text}")
        elif t == "result":
            note(f"   (turn done: {e.get('subtype')}, {e.get('duration_ms')} ms)"); return
    note("   (turn TIMED OUT)")

ASK = "List the names of your tools that start with mcp__proto, names only, or say 'none'."
turn(f"Server down at client start. {ASK}")
start(); time.sleep(6)
turn(f"{ASK} Then call mcp__proto__proto_pid if you have it and quote its result exactly.")
stop(); start(extra=True); time.sleep(6)
turn(f"The server restarted with an extra tool. {ASK} Call mcp__proto__proto_pid, and mcp__proto__proto_added if you have it. Quote results.")
stop(); time.sleep(1)
turn("The server is down now. Call mcp__proto__proto_pid three times, as three separate calls one after another, and quote each result or error exactly.")
start(extra=True); time.sleep(6)
turn(f"The server is back. {ASK} Then call mcp__proto__proto_pid and quote its result.")
if PNG:
    turn("Call mcp__proto__proto_big once and say in one sentence what the image shows.")
stop(); claude.stdin.close(); claude.wait(timeout=60); note("== done")
