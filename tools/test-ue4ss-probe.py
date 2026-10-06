"""Execute the real Lua scripts with mocked UE4SS objects, not a game.

Requires lupa in the developer's Python environment. No engine or game files
are opened. Output frames can also be checked with ProbeHost replay.
"""
import json
import pathlib
import sys
import tempfile
import time
import argparse
from lupa import LuaRuntime

repo = pathlib.Path(__file__).resolve().parents[1]
scripts = repo / "runtime/ue4ss/RegretPillProbe/scripts"
checks = 0
arguments = argparse.ArgumentParser()
arguments.add_argument("--frames-output", type=pathlib.Path)
options = arguments.parse_args()


def check(condition, name):
    global checks
    assert condition, name
    checks += 1
    print("PASS", name)


def runtime():
    lua = LuaRuntime(unpack_returned_tuples=True)
    lua.globals().package.path = str(scripts / "?.lua").replace("\\", "/") + ";" + lua.globals().package.path
    lua.execute("""
        GameThread = false
        Reads = 0
        Captures = 0
        Printed = {}
        function print(...) Printed[#Printed + 1] = table.concat({...}, " ") end
        function ExecuteInGameThread(callback)
            Captures = Captures + 1
            GameThread = true; callback(); GameThread = false
        end
        function LoopAsync(interval, callback) Tick = callback end
        function FindFirstOf(class)
            assert(GameThread, "object access outside game thread")
            Reads = Reads + 1
            return {
                IsValid = function() return true end,
                Pawn = {
                    IsValid = function() return true end,
                    K2_GetActorLocation = function() return { X = 10, Y = 20, Z = 30 } end,
                    GetWorld = function() return {
                        IsValid = function() return true end,
                        GetFullName = function() return "FixtureWorld /Fixture/Map" end
                    } end
                }
            }
        end
        local open = io.open
        io.open = function(...)
            assert(not GameThread, "disk IO in game thread")
            return open(...)
        end
    """)
    return lua


lua = runtime()
lua.execute((scripts / "main.lua").read_text(encoding="utf-8"))
check(lua.globals().Tick is None and lua.globals().Reads == 0, "probe disabled by default")

with tempfile.TemporaryDirectory(prefix="RegretPill-lua-") as directory:
    root = pathlib.Path(directory)
    inbox = root / "inbox"
    inbox.mkdir()
    lease, heartbeat, ack = root / "lease.txt", root / "heartbeat.txt", root / "ack.txt"
    session_id = "1" * 32
    lease.write_text(f"armed\nphantom-blade-zero\n{session_id}\n", encoding="utf-8")
    heartbeat.write_text(str(int(time.time())), encoding="utf-8")
    ack.write_text("0", encoding="utf-8")
    config_path = root / "session.lua"
    config_path.write_text("return { Enabled=true, GameId='phantom-blade-zero', SessionId='" + session_id
        + "', InboxPath=" + json.dumps(str(inbox)) + ", LeasePath=" + json.dumps(str(lease))
        + ", HeartbeatPath=" + json.dumps(str(heartbeat)) + ", AckPath=" + json.dumps(str(ack))
        + ", GameBuild='fixture-v1', IsSynthetic=true }", encoding="utf-8")
    lua = runtime()
    lua.globals().config_path = str(config_path)
    lua.execute("package.loaded.config = {Enabled=true, SessionConfigPath=config_path, SampleIntervalMs=500}")
    lua.execute((scripts / "main.lua").read_text(encoding="utf-8"))
    tick = lua.globals().Tick
    check(tick() is False and not list(inbox.glob("*.json")), "capture is separate from disk write")
    tick()
    frame = json.loads(next(inbox.glob("*.json")).read_text(encoding="utf-8"))
    check(frame["position"] == {"x": 10, "y": 20, "z": 30, "unit": "centimeters"}, "reflected position transported")
    check(frame["phase"] == "unknown" and frame["facts"] == {}, "generic probe does not invent task or gameplay state")
    check(frame["gameId"] == "phantom-blade-zero" and frame["sessionId"] == session_id
        and frame["isSynthetic"] is True and frame["sequence"] == 1, "frame carries identity and fixture provenance")
    check(isinstance(frame["events"], list) and isinstance(frame["capabilities"], list), "empty arrays use protocol array encoding")
    lua.execute("package.loaded.collector.read = function() error('fixture read failure') end")
    tick()  # Commit the prior capture, then encounter read failure.
    tick()  # Commit unknown state.
    failed = json.loads((inbox / "0000000000000003.json").read_text(encoding="utf-8"))
    check(failed["phase"] == "unknown" and failed["capabilities"] == [] and failed["facts"] == {},
        "read failure produces explicit unknown state")
    for _ in range(140):
        tick()
    check(len(list(inbox.glob("*.json"))) == 128, "Lua producer bounds pending frame count")
    reads = lua.globals().Captures
    for _ in range(20):
        tick()
    check(lua.globals().Captures == reads, "backpressure stops additional game sampling")
    messages = list(lua.globals().Printed.values())
    check(sum("object read failed:" in message for message in messages) == 1, "persistent read error is logged once")
    lease.write_text("armed\nphantom-blade-zero\n" + "2" * 32 + "\n", encoding="utf-8")
    check(tick() is True, "replaced session stops probe")
    lease.write_text(f"armed\nphantom-blade-zero\n{session_id}\n", encoding="utf-8")
    heartbeat.write_text(str(int(time.time()) - 31), encoding="utf-8")
    check(tick() is True, "expired host heartbeat stops probe")

lua = runtime()
lua.execute("Encoder = require('json')")
special = '后悔药"\\\n\t\x01'
check(json.loads(lua.globals().Encoder.encode(special)) == special, "JSON preserves Unicode and escapes control characters")
if options.frames_output:
    options.frames_output.parent.mkdir(parents=True, exist_ok=True)
    options.frames_output.write_text("\n".join(json.dumps(item, ensure_ascii=False) for item in [frame, failed]) + "\n", encoding="utf-8")
print(f"All {checks} Lua probe checks passed; no real game validation.")
