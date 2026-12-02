"""Disassemble a VA range of the unwrapped eboot.elf (segments only, no sections). Usage: disasm.py <elf> <start_hex> <end_hex>"""
import struct, sys, capstone
d = open(sys.argv[1], 'rb').read()
start, end = int(sys.argv[2], 16), int(sys.argv[3], 16)
phoff = struct.unpack_from('<Q', d, 0x20)[0]; n = struct.unpack_from('<H', d, 0x38)[0]
segs = [struct.unpack_from('<IIQQQQQQ', d, phoff + i * 56) for i in range(n)]
def rd(va, size):
    for t, fl, off, v, pa, fs, ms, al in segs:
        if t == 1 and v <= va < v + fs:
            return d[off + va - v: off + va - v + size]
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
for i in md.disasm(rd(start, end - start + 16), start):
    if i.address > end: break
    print(f'{i.address:#x}: {i.mnemonic} {i.op_str}')
