"""Exercise real window and service processes on a private Xvfb/PipeWire bus."""
import json
import os
from pathlib import Path
import shutil
import subprocess as sp
import sys
import time

if os.getenv("ARS_PRIVATE_AUDIO_TEST") != "1" or os.getenv("ARS_LOCAL_ONLY") != "1":
    raise SystemExit("Run scripts/test-pipewire.sh --window|--portal PATH/AudioRelaySharp")

gui = Path(sys.argv[1]).resolve()
cli = gui.with_name("audiorelaysharp-cli")
root = Path(os.environ["XDG_RUNTIME_DIR"])
profile = Path(os.environ["ARS_PROFILE"])
assert profile == root / "window"
profile.mkdir()
settings = profile / "settings.json"
wayland = sys.argv[2] == "--portal"
settings.write_text(json.dumps({"MicHotkeys": wayland, "Updates": {"Disabled": True}}))
peer = dict(os.environ, ARS_PROFILE=str(root / "phone"))
app = phone = compositor = portal = None


def command(*args, env=None, ok=True):
    result = sp.run([cli, *args, "--json"], capture_output=True, text=True, timeout=10, env=env)
    data = json.loads(result.stdout)
    assert data["ok"] == ok == (result.returncode == 0), (args, data, result.stderr)
    return data


def state(env=None):
    return command("status", env=env)["state"]


def wait(condition, label, seconds=10):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        if portal:
            portal.pump()
        if result := condition():
            return result
        time.sleep(.055)
    raise AssertionError("Timeout waiting for " + label)


def input_event(*args):
    return sp.check_output(["xdotool", *map(str, args)], text=True, timeout=5).strip()


def click(x, y):
    input_event("mousemove", "--window", window, x, y, "click", 1)
    time.sleep(.27)


def gone(pid):
    path = Path(f"/proc/{pid}/stat")
    try:
        return path.read_text().rsplit(") ", 1)[1].startswith("Z")
    except FileNotFoundError:
        return True


def launch(env=None):
    global app, window
    app = sp.Popen([gui, "--software"], env=env)
    if wayland:
        wait(lambda: portal.bound, "portal bind")
    else:
        window = input_event("search", "--sync", "--onlyvisible", "--name", "^AudioRelaySharp$")
        assert "\n" not in window
    time.sleep(.42)
    pid = state()["processId"]
    assert pid != app.pid
    assert Path(f"/proc/{pid}/cmdline").read_bytes().split(b"\0", 1)[0].endswith(b"audiorelaysharp-cli")
    return pid


def close():
    click(1070, 34)
    assert app.wait(timeout=8) == 0


def pair():
    global phone
    sp.run(["pw-cli", "create-node", "adapter",
            "{ factory.name=support.null-audio-sink node.name=ars.test.mic media.class=Audio/Source "
            "object.linger=true audio.position=[ FL FR ] }"], check=True, timeout=4)
    phone = sp.Popen([cli, "serve"], env=peer, stdin=sp.DEVNULL)
    command("route", "host", "virtual", "virtual", env=peer)
    command("host", "on", env=peer)
    command("route", "client", "mic", "virtual", "128", "32")
    command("connect", "127.0.0.1:" + str(state(peer)["port"]))
    left = wait(lambda: state()["requests"], "window pair request")[0]
    right = wait(lambda: state(peer)["requests"], "peer pair request")[0]
    assert left["code"] == right["code"]
    command("allow", left["code"])
    command("allow", right["code"], env=peer)
    wait(lambda: packets() > 10, "audio")
    wait(lambda: packets(peer) > 10, "microphone")
    time.sleep(.4)


def packets(env=None):
    links = state(env)["links"]
    return links[0]["received"] if links else 0


def muted(expected):
    wait(lambda: state()["micMuted"] == expected, f"micMuted={expected}", 4)


def config(name, value):
    wait(lambda: json.loads(settings.read_text()).get(name) == value, f"{name}={value}")


def x11():
    # External runtimes such as AppImageHub can mount a read-only download.
    # Launch the service from the mounted directory without changing its permissions.
    image = root / "BeingTested.AppImage"
    image.touch(mode=0o644)
    pid = launch(dict(os.environ, APPDIR=str(gui.parent), APPIMAGE=str(image)))
    close()
    wait(lambda: gone(pid), "AppDir service shutdown")
    assert not os.access(image, os.X_OK)
    print("Externally mounted AppImage started its bundled service")

    # Record actual picker scans without replacing the private PipeWire graph.
    probe = root / "pw-dump"
    scanned = root / "device-scan"
    probe.write_text('#!/bin/sh\n: > "$XDG_RUNTIME_DIR/device-scan"\nexec "$ARS_TEST_PW_DUMP" "$@"\n')
    probe.chmod(0o700)
    env = dict(os.environ, PATH=str(root) + os.pathsep + os.environ["PATH"],
               ARS_TEST_PW_DUMP=shutil.which("pw-dump") or "false")
    pid = launch(env)
    assert not scanned.exists(), "idle dashboard enumerated audio devices"
    click(526, 34)
    wait(scanned.exists, "audio routing device scan")
    print("Dashboard deferred PipeWire enumeration until opening Audio routing")
    click(620, 34)
    click(1018, 289)
    config("StopServiceOnClose", False)
    click(630, 460)
    click(470, 455)
    input_event("key", "ctrl+shift+y")
    time.sleep(.25)
    click(544, 562)
    config("MicHotkeys", True)
    config("MicShortcut", "Control+Shift+KeyY")
    input_event("key", "Escape")
    pair()
    input_event("key", "ctrl+shift+y")
    muted(True)
    command("set", "ptt", "on")
    time.sleep(.3)
    input_event("keydown", "ctrl", "keydown", "shift", "keydown", "y")
    muted(False)
    input_event("keyup", "ctrl")
    muted(True)
    input_event("keyup", "y", "keyup", "shift")
    print("X11 recorded shortcut, toggle and modifier-first release passed")
    before = packets()
    close()
    wait(lambda: packets() > before + 30, "streaming without window")
    assert state()["processId"] == pid == launch()
    print("Window detached and reattached with duplex stream alive", pid)
    command("disconnect", "all")
    wait(lambda: not state()["links"], "disconnect")
    click(620, 34)
    click(1018, 289)
    config("StopServiceOnClose", True)
    click(245, 354)
    wait(lambda: gone(pid), "restarted service")
    new = wait(lambda: state()["processId"] != pid and state()["processId"], "replacement service")
    time.sleep(.6)
    command("set", "ptt", "off")
    command("mic", "on")
    time.sleep(.55)
    input_event("key", "ctrl+shift+y")
    muted(True)
    click(122, 350)
    wait(lambda: gone(new), "manual stop")
    assert app.poll() is None
    time.sleep(.5)
    click(465, 221)
    time.sleep(.6)
    last = state()["processId"]
    close()
    wait(lambda: gone(last), "exit with window")
    print("Restart, explicit stop, start and shutdown on close passed")


def terminal_window():
    global window
    # A launcher can also release its copy of the original file after mounting it.
    env = dict(os.environ, APPDIR=str(gui.parent), APPIMAGE=str(root / "removed.AppImage"))
    with sp.Popen([cli, "serve"], env=env, stdin=sp.DEVNULL) as service:
        try:
            assert state()["processId"] == service.pid
            # Waiting for captured output must finish while the window is open.
            sp.run([cli, "gui"], capture_output=True, check=True, timeout=8)
            window = input_event("search", "--sync", "--onlyvisible", "--name", "^AudioRelaySharp$")
            time.sleep(.45)
            assert "\n" not in window and state()["processId"] == service.pid
            click(1070, 34)
            assert service.wait(timeout=8) == 0
        finally:
            if service.poll() is None:
                service.kill()
    print("CLI gui returned immediately, attached to serve and honored stop on close")


def wayland_test():
    global compositor, portal
    from shortcut_portal import Portal, nested_niri
    portal = Portal()
    compositor = nested_niri(root, wait, input_event)
    launch()
    assert portal.preferred == "CTRL+ALT+m"
    assert "backend: Wayland" in (root / "host.log").read_text()
    pair()
    portal.activate("not-our-session")
    portal.activate("wrong-shortcut")
    time.sleep(.35)
    assert not state()["micMuted"]
    portal.activate()
    muted(True)
    portal.activate()
    time.sleep(.2)
    assert state()["micMuted"], "duplicate activation"
    portal.release()
    command("set", "ptt", "on")
    time.sleep(.36)
    portal.activate()
    muted(False)
    portal.release()
    muted(True)
    portal.activate()
    muted(False)
    portal.remap()
    muted(True)
    portal.activate()
    muted(False)
    portal.close()
    muted(True)
    portal.activate()
    time.sleep(.3)
    assert state()["micMuted"], "stale portal activation after session close"
    print("Wayland portal identity, preferred trigger, hold, release, remap and loss passed")
    input_event("keydown", "ctrl", "keydown", "alt", "keydown", "m")
    muted(False)
    input_event("keyup", "m", "keyup", "alt", "keyup", "ctrl")
    muted(True)
    print("Native Wayland local push-to-talk after portal loss passed")


try:
    if wayland:
        wayland_test()
    else:
        x11()
        terminal_window()
finally:
    for env in (None, peer):
        sp.run([cli, "shutdown"], capture_output=True, timeout=5, env=env)
    for child in (app, phone, compositor):
        if child is not None and child.poll() is None:
            child.terminate()
            try:
                child.wait(5)
            except sp.TimeoutExpired:
                child.kill()
