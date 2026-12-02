"""List the game's assert sites: `call <reporter>; test eax,eax; je short; int 0x41` in an eboot ELF.

Read-only. Usage: python Tools/find_asserts.py Build/elf-input/eboot.elf [--reporter 0x1b3dd20]
Prints one line per site: VA of `int 0x41`, VA of the call, and the source file/line passed to the reporter
when it can be read from `lea rdi/rcx, [rip+x]` / `mov esi, imm` just before the call.
"""
import argparse
import re
import struct


def load_segments(data):
    phoff = struct.unpack_from("<Q", data, 0x20)[0]
    phentsize, phnum = struct.unpack_from("<HH", data, 0x36)
    segs = []
    for i in range(phnum):
        p_type, _flags, off, vaddr, _pa, filesz, _memsz, _al = struct.unpack_from("<IIQQQQQQ", data, phoff + i * phentsize)
        if p_type == 1 and filesz:
            segs.append((vaddr, off, filesz))
    return segs


def va_to_off(segs, va):
    for vaddr, off, size in segs:
        if vaddr <= va < vaddr + size:
            return off + va - vaddr
    return None


def cstr(data, segs, va):
    off = va_to_off(segs, va)
    if off is None:
        return "?"
    end = data.find(b"\0", off, off + 512)
    return data[off:end].decode("latin-1", "replace")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("elf")
    ap.add_argument("--reporter", type=lambda s: int(s, 0), default=0x1B3DD20)
    ap.add_argument("--filter", default="", help="substring of the source path to keep")
    args = ap.parse_args()
    data = open(args.elf, "rb").read()
    segs = load_segments(data)
    pat = re.compile(rb"\xe8(....)\x85\xc0\x74.\xcd\x41", re.S)
    count = 0
    for vaddr, off, size in segs:
        blob = data[off:off + size]
        for m in pat.finditer(blob):
            call_va = vaddr + m.start()
            target = (call_va + 5 + struct.unpack("<i", m.group(1))[0]) & 0xFFFFFFFFFFFFFFFF
            if target != args.reporter:
                continue
            int_va = call_va + 9
            # Look back up to 48 bytes for `mov esi, imm32` (line) and `lea r??, [rip+disp]` (strings).
            back = blob[max(0, m.start() - 48):m.start()]
            base = call_va - len(back)
            line = None
            mm = list(re.finditer(rb"\xbe(....)", back, re.S))
            if mm:
                line = struct.unpack("<I", mm[-1].group(1))[0]
            strs = []
            for lm in re.finditer(rb"[\x48\x4c]\x8d([\x05\x0d\x15\x1d\x25\x2d\x35\x3d])(....)", back, re.S):
                tgt = base + lm.end() + struct.unpack("<i", lm.group(2))[0]
                strs.append(cstr(data, segs, tgt))
            src = next((s for s in strs if s.endswith((".cpp", ".h", ".hpp", ".inl"))), "")
            if args.filter and args.filter not in src:
                continue
            expr = next((s for s in strs if s != src and not s.startswith(("D:", "/"))), "")
            print(f"int41=0x{int_va:x} call=0x{call_va:x} {src.split(chr(92))[-1]}:{line} {expr}")
            count += 1
    print(f"total={count}")


if __name__ == "__main__":
    main()
