"""Exercise the published client under Xfwm4 or a nested Wayland compositor."""

import json
import os
from pathlib import Path
import subprocess as sp
import sys
import tempfile
import time

from PIL import ImageGrab


def wait_for(check, label, seconds=5):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        result = check()
        if result:
            return result
        time.sleep(.06)
    raise AssertionError(f"Timed out waiting for {label}")


def command(*args):
    return sp.check_output(list(map(str, args)), text=True).strip()


def pointer(*args):
    command("xdotool", *args)


def bounds():
    if "NIRI_SOCKET" in os.environ:
        # Niri also draws the pointer into the nested output. Ask the private
        # compositor for the floating window rectangle, excluding its pointer.
        views = json.loads(command("niri", "msg", "-j", "windows"))
        if not views:
            return None
        assert len(views) == 1 and views[0]["app_id"] == "AudioRelaySharp"
        layout = views[0]["layout"]
        left, top = layout["tile_pos_in_workspace_view"] or (0, 0)
        width, height = layout["window_size"]
        return int(left), int(top), int(left + width), int(top + height)
    # The private display is black and has no other clients or decorations.
    # Use XGetImage on the outer Xvfb screen for both backends.
    return ImageGrab.grab(xdisplay=os.environ["DISPLAY"]).getbbox()


def drag(x, y, dx, dy):
    pointer("mousemove", x, y, "sleep", .08, "mousedown", 1, "sleep", .08)
    for step in range(1, 5):
        pointer("mousemove", x + dx * step // 4, y + dy * step // 4, "sleep", .05)
    pointer("mouseup", 1)


def click(x, y, count=1):
    pointer("mousemove", x, y, "sleep", .06, "click", "--repeat", count, "--delay", 90, 1)


def exercise(app, backend):
    def initial_frame():
        area = bounds()
        if area and area[2] - area[0] == 1100 and area[3] - area[1] == 744:
            return area

    area = wait_for(initial_frame, "a single undecorated 1100 × 744 client", 15)
    expected = "X11" if backend == "X11" else "Wayland"
    assert "backend: " + expected in Path("host.log").read_text()
    print(backend, "single client frame", area)
    if backend == "X11":
        xid = command("xdotool", "search", "--onlyvisible", "--name", "^AudioRelaySharp$")
        hints = command("xprop", "-id", xid, "_MOTIF_WM_HINTS", "_NET_FRAME_EXTENTS")
        assert "0x2, 0x0, 0x0" in hints and "0, 0, 0, 0" in hints, hints
    else:
        protocol = Path("client.log").read_text(errors="replace")
        assert 'set_app_id("AudioRelaySharp")' in protocol
        if "zxdg_decoration_manager_v1" in protocol:
            assert ".set_mode(1)" in protocol

    l, t, r, b = area
    drag(l + 140, t + 33, 48, 32)
    wait_for(lambda: bounds() != area, "drag by wordmark")
    time.sleep(.2)
    normal = bounds()
    l, t, r, b = normal
    assert l > area[0] and t > area[1] and (r-l, b-t) == (1100, 744), normal
    print(backend, "drag", normal)

    # Put a sheet under the caption. Window controls must remain accessible.
    click(l + 920, t + 456)
    time.sleep(.3)
    click(r - 70, t + 33)
    full = (0, 0, 1600, 1000)
    wait_for(lambda: bounds() == full, "maximize above sheet")
    # Keep the screen corner inside the close target, even with rounded faces.
    def close_hovered():
        red, green, blue = ImageGrab.grab(xdisplay=os.environ["DISPLAY"]).getpixel((1580, 27))[:3]
        return red > 160 and green < 90 and blue < 110

    pointer("mousemove", 1599, 0)
    wait_for(close_hovered, "close hover at the outermost maximized pixel")
    print(backend, "maximized top-right corner reaches close")
    click(1530, 33)
    wait_for(lambda: bounds() == normal, "restore previous position and size")
    pointer("key", "Escape")
    time.sleep(.25)
    click(l + 140, t + 32, 2)
    wait_for(lambda: bounds() == full, "double-click maximize")
    click(140, 32, 2)
    wait_for(lambda: bounds() == normal, "double-click restore")
    print(backend, "maximize and restore via button and double-click")

    for edge in ("n", "ne", "e", "se", "s", "sw", "w", "nw"):
        x = l+2 if "w" in edge else r-2 if "e" in edge else (l+r)//2
        y = t+2 if "n" in edge else b-2 if "s" in edge else (t+b)//2
        dx = -12 if "w" in edge else 12 if "e" in edge else 0
        dy = -12 if "n" in edge else 12 if "s" in edge else 0
        drag(x, y, dx, dy)
        l, t, r, b = l+min(0, dx), t+min(0, dy), r+max(0, dx), b+max(0, dy)
        wait_for(lambda: bounds() == (l, t, r, b), "resize " + edge)
    print(backend, "all eight resize directions")

    click(r - 110, t + 33)
    wait_for(lambda: bounds() is None, "minimize")
    assert app.poll() is None
    if backend == "niri":
        sp.run([app.args[0]], check=True, timeout=5)
        normal = wait_for(bounds, "relaunch on the same profile")
        assert (normal[2] - normal[0], normal[3] - normal[1]) == (r - l, b - t)
        assert app.poll() is None
        assert json.loads(command("niri", "msg", "-j", "windows"))[0]["pid"] == app.pid
        l, t, r, b = normal
    elif backend == "X11":
        pointer("windowactivate", xid)
    else:
        pointer("keydown", "Alt_L", "key", "Tab", "keyup", "Alt_L")
    wait_for(lambda: bounds() == (l, t, r, b), "reactivate")
    drag(r - 2, b - 2, 360 - (r-l), 500 - (b-t))
    wait_for(lambda: bounds() == (l, t, l+390, t+520), "minimum size")
    click(l + 367, t + 30)
    assert app.wait(timeout=6) == 0
    print(backend, "minimize, reactivate and close at 390 × 520")


def check_backend(executable, display, override, expected):
    # Weston exposes xdg-shell without a server-side title bar. Xvfb also
    # provides DISPLAY, so a client that forgets to opt in falls back to X11.
    env = dict(os.environ, WAYLAND_DISPLAY=display, WAYLAND_DEBUG="client", XDG_SESSION_TYPE="wayland")
    if override:
        env["AWAUI_LINUX_BACKEND"] = override
    host = Path("host.log")
    host.write_text("")
    with open("client.log", "w") as output, sp.Popen(
        [executable, "--software"], env=env, stdout=output, stderr=output
    ) as app:
        try:
            wait_for(lambda: "renderer: " in host.read_text(), "renderer selection", 15)
            assert "backend: " + expected in host.read_text(), host.read_text()
            if expected == "Wayland":
                def protocol():
                    return Path("client.log").read_text(errors="replace")

                wait_for(lambda: ".attach(" in protocol(), "Wayland frame")
                assert 'set_app_id("AudioRelaySharp")' in protocol()
                assert "zxdg_decoration_manager_v1" not in protocol()
            else:
                sp.run(["xdotool", "search", "--sync", "--onlyvisible", "--pid", str(app.pid),
                        "--name", "^AudioRelaySharp$"], check=True, timeout=5, stdout=sp.DEVNULL)
            print("Weston", display, override or "auto", "selected", expected)
        finally:
            if app.poll() is None:
                app.terminate()


def session(executable, backend):
    if backend == "X11":
        wm = ["xfwm4", "--compositor=off"]
    elif backend == "weston":
        wm = ["weston", "--no-config", "--backend=headless", "--renderer=pixman", "--shell=kiosk",
              "--socket=wayland-test", "--idle-time=0"]
    elif backend == "niri":
        Path("test.kdl").write_text("""
animations { off; }
hotkey-overlay { skip-at-startup; }
xwayland-satellite { off; }
layout {
    gaps 0
    focus-ring { off; }
}
window-rule { open-floating true; }
""")
        wm = ["niri", "-c", "test.kdl"]
    else:
        config = Path("config/labwc")
        config.mkdir(parents=True)
        (config / "rc.xml").write_text(
            "<labwc_config><keyboard><default /></keyboard></labwc_config>")
        wm = ["labwc"]
    with open("wm.log", "w") as log, sp.Popen(
        wm, stdout=log, stderr=log, env=dict(os.environ, WLR_BACKENDS="x11", WLR_RENDERER="pixman",
                                             WINIT_UNIX_BACKEND="x11", LIBGL_ALWAYS_SOFTWARE="1")
    ) as compositor:
        try:
            if backend == "X11":
                wait_for(lambda: "window id" in command("xprop", "-root", "_NET_SUPPORTING_WM_CHECK"), "Xfwm4")
            else:
                socket = wait_for(lambda: next((p for p in Path.cwd().glob("wayland-*") if p.is_socket()), None),
                                  "Wayland socket")
                if backend == "weston":
                    check_backend(executable, socket.name, None, "Wayland")
                    check_backend(executable, socket.name, "x11", "X11")
                    check_backend(executable, socket.name, "wayland", "Wayland")
                    check_backend(executable, "wayland-missing", None, "X11")
                    return
                if backend == "niri":
                    ipc = wait_for(lambda: next(Path.cwd().glob("niri.*.sock"), None), "private niri socket")
                    os.environ.update(NIRI_SOCKET=str(ipc), XDG_CURRENT_DESKTOP="niri")
                ids = wait_for(lambda: command("xdotool", "search", "--onlyvisible", "--maxdepth", 1,
                                               "--name", ".*").splitlines()[1:], "nested output")
                pointer("windowmove", ids[0], 0, 0, "windowsize", ids[0], 1600, 1000, "windowfocus", ids[0])
                os.environ.update(WAYLAND_DISPLAY=socket.name, WAYLAND_DEBUG="client", XDG_SESSION_TYPE="wayland")
                time.sleep(.3)
            # Leave backend selection on automatic. Both sockets exist for Wayland.
            with open("client.log", "w") as output, sp.Popen(
                [executable, "--software"], stdout=output, stderr=output
            ) as app:
                try:
                    exercise(app, backend)
                finally:
                    if app.poll() is None:
                        app.terminate()
        finally:
            compositor.terminate()


def isolated(executable, backend):
    with tempfile.TemporaryDirectory(prefix="ars-window-") as work:
        env = dict(PATH=os.environ["PATH"], LANG="C.UTF-8", HOME=work,
                   XDG_RUNTIME_DIR=work, XDG_CONFIG_HOME=work + "/config", XDG_SESSION_TYPE="x11",
                   ARS_PROFILE=work + "/profile", AWAUI_LINUX_LOG=work + "/host.log",
                   NO_AT_BRIDGE="1", GIO_USE_VFS="local")
        # Drop all inherited display sockets and create a private network with only loopback.
        sp.run(["unshare", "-Ucn", "--keep-caps", "sh", "-ec", 'ip link set lo up && exec "$@"', "_",
                "dbus-run-session", "--", "xvfb-run", "-a", "-s", "-screen 0 1600x1000x24 -nolisten tcp",
                sys.executable, "-u", str(Path(__file__).resolve()), str(Path(executable).resolve()),
                backend, "--private"], env=env, cwd=work, check=True, timeout=90)


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[3] == "--private" and os.environ.get("ARS_PROFILE") == os.getcwd() + "/profile":
        session(sys.argv[1], sys.argv[2])
    elif len(sys.argv) == 3 and sys.argv[2] in ("X11", "Wayland", "niri", "weston"):
        isolated(sys.argv[1], sys.argv[2])
    else:
        sys.exit("Usage: python3 tests/Linux/titlebar.py /path/to/AudioRelaySharp X11|Wayland|niri|weston")
