"""Frame pacing and memory summary of a recorded session (launcher setting record=1).

Usage: python -I Tools/frame_stats.py Logs/measure_<date>_<time> [more folders...]

Reads frames.txt (one line per presented frame: microseconds since the frame before, written with KYTY_FRAME_TIMES)
and the [kyty-memory] lines of session.log. License: GPL-2.0-only (see LICENSE).
"""
import re
import statistics
import sys
from pathlib import Path

SKIP_SECONDS = 20.0   # loading and the first shader compiles


def frames(folder):
    path = folder / "frames.txt"
    if not path.exists():
        return None
    values = [int(line) / 1000.0 for line in path.read_text().split() if line.isdigit()]
    elapsed, start = 0.0, 0
    for index, value in enumerate(values):
        elapsed += value
        if elapsed >= SKIP_SECONDS * 1000.0:
            start = index + 1
            break
    return values[start:]


def describe(times):
    if not times:
        return "no frames after the first %d s" % SKIP_SECONDS
    ordered = sorted(times)
    total = sum(times) / 1000.0
    worst_1 = ordered[int(len(ordered) * 0.99):]
    lines = [
        "frames %d over %.0f s, average %.2f fps" % (len(times), total, len(times) / total),
        "frame time median %.2f ms, 99th percentile %.2f ms, worst %.0f ms" % (statistics.median(times), ordered[int(len(ordered) * 0.99)], ordered[-1]),
        "1%% low %.1f fps" % (1000.0 / statistics.mean(worst_1)),
    ]
    # At 60 fps a frame should take 16.7 ms; on screen it is a whole number of display refreshes.
    even = sum(1 for t in times if 14.5 <= t <= 19.0)
    lines.append("frames within 14.5-19 ms: %.1f%%" % (100.0 * even / len(times)))
    for limit in (25, 34, 50, 100):
        count = sum(1 for t in times if t > limit)
        lines.append("frames over %3d ms: %5d (%.2f per minute)" % (limit, count, count / (total / 60.0)))
    return "\n".join(lines)


def memory(folder):
    path = folder / "session.log"
    if not path.exists():
        return []
    pattern = re.compile(r"\[kyty-memory\] private (\d+) MiB working set (\d+) MiB video (\d+) of (\d+) MiB host-visible (\d+) MiB")
    return [tuple(int(v) for v in m.groups()) for m in pattern.finditer(path.read_text(errors="replace"))]


def main():
    for name in sys.argv[1:]:
        folder = Path(name)
        print("==", folder.name)
        times = frames(folder)
        print(describe(times) if times is not None else "no frames.txt")
        samples = memory(folder)
        if samples:
            first, peak = samples[0], tuple(max(s[i] for s in samples) for i in range(5))
            print("memory MiB (first / peak): private %d / %d, working set %d / %d, video %d / %d of %d, host-visible %d / %d"
                  % (first[0], peak[0], first[1], peak[1], first[2], peak[2], peak[3], first[4], peak[4]))


if __name__ == "__main__":
    main()
