"""Aggregate call stacks from Tools/sample_stacks.ps1 into self and inclusive per-function percentages.

Usage: python Tools/aggregate_stacks.py Logs/stacks.txt --exe <module with debug info> [--image-base 0x140000000]
       [--symbolizer path/to/llvm-symbolizer.exe] [--top 40] [--focus FUNC]
Frames of the given module are symbolized with llvm-symbolizer (needs its debug information);
other modules are reported by module name. --focus prints the callers of FUNC.
"""
import argparse
import collections
import glob
import os
import subprocess


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("stacks")
    ap.add_argument("--exe", required=True)
    ap.add_argument("--symbolizer", default="")
    ap.add_argument("--image-base", type=lambda s: int(s, 0), default=0x140000000)
    ap.add_argument("--top", type=int, default=40)
    ap.add_argument("--focus", default="")
    args = ap.parse_args()
    sym = args.symbolizer or (glob.glob("Tools/toolchains/llvm/*/bin/llvm-symbolizer.exe") or ["llvm-symbolizer"])[0]
    exe_name = os.path.basename(args.exe).lower()

    stacks = [line.strip().split(";") for line in open(args.stacks) if line.strip()]
    # Caller frames hold return addresses (the instruction after the call); step back one byte so they
    # resolve to the calling function, not the next one.
    for s in stacks:
        for i in range(1, len(s)):
            mod, _, off = s[i].partition("+")
            if off:
                s[i] = f"{mod}+0x{int(off, 16) - 1:x}"
    addrs = sorted({f for s in stacks for f in s if f.lower().startswith(exe_name + "+")})
    names = {}
    if addrs:
        inp = "\n".join(hex(args.image_base + int(a.split("+", 1)[1], 16)) for a in addrs) + "\n"
        out = subprocess.run([sym, f"--obj={args.exe}", "--no-inlines", "-f", "--output-style=GNU"],
                             input=inp, capture_output=True, text=True).stdout.splitlines()
        funcs = out[0::2]
        for a, fn in zip(addrs, funcs):
            names[a] = fn.split("(")[0].strip()

    def name(frame):
        if frame in names:
            return names[frame]
        return frame.split("+")[0]

    n = len(stacks)
    self_c = collections.Counter()
    incl = collections.Counter()
    callers = collections.Counter()
    for s in stacks:
        fs = [name(f) for f in s]
        self_c[fs[0]] += 1
        for f in set(fs):
            incl[f] += 1
        if args.focus:
            for i, f in enumerate(fs):
                if args.focus in f and i + 1 < len(fs):
                    callers[fs[i + 1]] += 1
                    break
    print(f"samples={n}")
    print("--- inclusive ---")
    for f, c in incl.most_common(args.top):
        print(f"{100 * c / n:5.1f}%  {f}")
    print("--- self ---")
    for f, c in self_c.most_common(args.top // 2):
        print(f"{100 * c / n:5.1f}%  {f}")
    if args.focus:
        print(f"--- callers of {args.focus} ---")
        for f, c in callers.most_common(15):
            print(f"{100 * c / n:5.1f}%  {f}")


if __name__ == "__main__":
    main()
