"""Summarise one Tools/bench_anykyty.ps1 run from AnyKyty's flip telemetry and console log.

Usage: python Tools/bench_report.py <run folder> [--name NAME] [--vars TEXT] [--append Logs/bench_anykyty.txt]

The sampling window is the span of the scripted right-stick pad events (camera panning). Reported:
  fps        mean presented frames per second in the window (present events, every 30 flips)
  worst30    slowest 30-flip chunk in the window, as fps
  slow       30-flip chunks below 55 fps / all chunks in the window
  gaps       [kyty-frames] gaps (long frames) inside the window, and their total
  loads      every LoadLevelResources time the game printed (level: seconds)
  startup    seconds the startup screen spent preparing known shaders and pipelines
"""
import argparse
import json
import re
from pathlib import Path


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("run")
    ap.add_argument("--name", default="")
    ap.add_argument("--vars", default="")
    ap.add_argument("--append", default="")
    ap.add_argument("--window-ns", nargs=2, type=int, default=None,
                    help="sampling window as steady-clock ns (QueryPerformanceCounter), from bench_anykyty.ps1")
    ap.add_argument("--tail", type=float, default=0,
                    help="fallback window: the last N seconds before the final present, minus 3 s")
    args = ap.parse_args()
    run = Path(args.run)
    presents, pads = [], []
    for line in (run / "videoout.jsonl").read_text(encoding="utf-8", errors="replace").splitlines():
        try:
            e = json.loads(line)
        except ValueError:
            continue
        if e.get("ev") == "present":
            presents.append((int(e["t_ns"]), int(e["n"])))
        elif e.get("ev") == "pad":
            # Only the benchmark's own pulses: right stick X exactly 0 or 255, Y and the left stick exactly centred
            # (a physical controller connected at the same time never holds these exact values).
            s = e.get("sticks", [])
            if len(s) == 4 and s[2] in (0, 255) and s[3] == 128 and s[0] == 128 and s[1] == 128:
                pads.append(int(e["t_ns"]))
    log = (run / "run.log").read_text(encoding="utf-8", errors="replace")
    loads = re.findall(r"LoadLevelResources: (\w+) : ([0-9.]+)", log)
    startup = re.search(r"manifest_release .*?elapsed_s=([0-9.]+)", log)
    gaps_all = [(int(t), int(ms)) for ms, t in re.findall(r"\[kyty-frames\] gap (\d+) ms @(\d+)", log)]
    out = {"name": args.name, "vars": args.vars}
    window = None
    if args.window_ns:
        window = tuple(args.window_ns)
    elif args.tail and presents:
        end = presents[-1][0] - 3_000_000_000
        window = (end - int(args.tail * 1e9), end)
    elif pads:
        window = (min(pads), max(pads))
    if window and len(presents) > 2:
        a, b = window
        w = [p for p in presents if a <= p[0] <= b]
        if len(w) >= 2:
            chunks = [(n1 - n0) / ((t1 - t0) / 1e9) for (t0, n0), (t1, n1) in zip(w, w[1:]) if t1 > t0]
            out["fps"] = (w[-1][1] - w[0][1]) / ((w[-1][0] - w[0][0]) / 1e9)
            out["worst30"] = min(chunks)
            out["slow"] = f"{sum(c < 55 for c in chunks)}/{len(chunks)}"
            g = [ms for t, ms in gaps_all if a <= t <= b]
            out["gaps"] = f"{len(g)} ({sum(g)} ms)"
            out["window_s"] = (b - a) / 1e9
    out["loads"] = ", ".join(f"{n}:{float(s):.1f}" for n, s in loads)
    out["startup_s"] = float(startup.group(1)) if startup else None
    parts = [args.name or run.name]
    if "fps" in out:
        parts += [f"fps {out['fps']:.1f}", f"worst30 {out['worst30']:.1f}", f"slow {out['slow']}",
                  f"gaps {out['gaps']}", f"window {out['window_s']:.0f}s"]
    else:
        parts.append("no sampling window found")
    parts += [f"startup {out['startup_s']}s", f"loads {out['loads']}", args.vars]
    line = " | ".join(parts)
    print(line)
    if args.append:
        with open(args.append, "a", encoding="utf-8") as f:
            f.write(line + "\n")


if __name__ == "__main__":
    main()
