"""Prepare the unwrapped eboot.elf (a build copy; the dump is never touched) for game patches.

Extends the first PT_LOAD (text) so its file bytes reach the next page boundary. The PPSA01325
timestep patch (Source/patches/PPSA01325.toml) places a code cave in that zero tail
(0x1f36b00..0x1f38000), and the relinker only patches bytes that are file-backed. The tail bytes are already zero in the
file and the next segment starts at that boundary, so only p_filesz/p_memsz change.

Usage: python -I Tools/prepare_eboot.py <eboot.elf>
"""
import struct
import sys

path = sys.argv[1]
with open(path, 'r+b') as f:
    d = bytearray(f.read())
    phoff = struct.unpack_from('<Q', d, 0x20)[0]
    phnum = struct.unpack_from('<H', d, 0x38)[0]
    loads = []
    for i in range(phnum):
        o = phoff + i * 56
        p_type, flags, off, va, pa, fs, ms, al = struct.unpack_from('<IIQQQQQQ', d, o)
        if p_type == 1:
            loads.append((o, off, va, fs, ms, al))
    o, off, va, fs, ms, al = loads[0]
    page = 0x4000
    new = ((va + fs + page - 1) & ~(page - 1)) - va
    next_off = min(x[1] for x in loads[1:])
    next_va = min(x[2] for x in loads[1:])
    if fs == new:
        print(f'text segment already ends at {va + fs:#x}')
        sys.exit(0)
    if ms != fs or off + new > next_off or va + new > next_va or any(d[off + fs:off + new]):
        sys.exit('refusing: tail is not free zero bytes before the next segment')
    struct.pack_into('<QQ', d, o + 32, new, new)  # p_filesz, p_memsz
    f.seek(0)
    f.write(d)
    print(f'text segment extended: filesz {fs:#x} -> {new:#x} (va end {va + new:#x})')
