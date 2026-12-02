"""Read-only validator for a decrypted PS5 game dump of Astro's Playroom (PPSA01325).

Usage: python -I Tools/check_dump.py <dump_dir> [--inventory out.csv]

Checks:
  * eboot.bin present as ELF or PS5 SELF/fSELF
  * SELF/fSELF validation is deferred to unwrap_self.py
  * sce_sys/param.json title id / content version
  * bundled modules in sce_module/ (ELF vs SELF)
  * optional CSV inventory (path, size) of every file
Never modifies anything inside <dump_dir>.
"""
import collections, csv, json, math, os, struct, sys

ELF_MAGIC = b"\x7fELF"
PS4_SELF_MAGIC = b"\x4f\x15\x3d\x1d"
PS5_SELF_MAGIC = b"\x54\x14\xf5\xee"
ET_NAMES = {0xFE00: "ET_SCE_EXEC", 0xFE10: "ET_SCE_DYNEXEC", 0xFE18: "ET_SCE_DYNAMIC",
            0xFE0C: "ET_SCE_RELEXEC", 0x2: "ET_EXEC", 0x3: "ET_DYN"}


def entropy(b: bytes) -> float:
    if not b:
        return 0.0
    c = collections.Counter(b)
    n = len(b)
    return -sum(v / n * math.log2(v / n) for v in c.values())


def classify(path: str) -> str:
    with open(path, "rb") as f:
        head = f.read(64)
        if head[:4] == ELF_MAGIC:
            e_type, e_machine = struct.unpack_from("<HH", head, 16)
            e_entry, e_phoff = struct.unpack_from("<QQ", head, 24)
            e_phnum = struct.unpack_from("<H", head, 56)[0]
            # sample entropy of the first PT_LOAD segment to detect encrypted payloads
            f.seek(e_phoff)
            ph = f.read(56 * e_phnum)
            hs = []
            for i in range(e_phnum):
                p_type, _, p_off, _, _, p_filesz = struct.unpack_from("<IIQQQQ", ph, i * 56)
                if p_type == 1 and p_filesz:
                    f.seek(p_off)
                    hs.append(entropy(f.read(min(p_filesz, 1 << 20))))
            h = f"loadH={','.join(f'{x:.2f}' for x in hs[:4])}"
            return (f"ELF {ET_NAMES.get(e_type, hex(e_type))} machine={e_machine:#x} "
                    f"entry={e_entry:#x} phnum={e_phnum} {h}")
        if head[:4] == PS5_SELF_MAGIC:
            return "PS5 SELF container (requires validation by unwrap_self.py)"
        if head[:4] == PS4_SELF_MAGIC:
            return "PS4 SELF container"
        return f"unknown magic {head[:4].hex()}"


def main() -> int:
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    root = sys.argv[1]
    inv = sys.argv[sys.argv.index("--inventory") + 1] if "--inventory" in sys.argv else None
    ok = True
    eboot = os.path.join(root, "eboot.bin")
    if os.path.isfile(eboot):
        c = classify(eboot)
        print(f"eboot.bin: {c}")
        if c.startswith("PS5 SELF container"):
            print("SELF detected: validation deferred to unwrap_self.py")
        elif not c.startswith("ELF"):
            ok = False
    else:
        print("eboot.bin: MISSING")
        ok = False
    pj = os.path.join(root, "sce_sys", "param.json")
    if os.path.isfile(pj):
        try:
            with open(pj, "r", encoding="utf-8-sig") as f:
                d = json.load(f)
            print(f"param.json: titleId={d.get('titleId')} contentVersion={d.get('contentVersion')} "
                  f"masterVersion={d.get('masterVersion')} requiredSystemSoftwareVersion="
                  f"{d.get('requiredSystemSoftwareVersion')}")
        except (OSError, ValueError) as e:
            print(f"param.json: unreadable ({e})")
    else:
        print("param.json: MISSING")
    for mdir in ("sce_module", "sce_modules", "prx"):
        p = os.path.join(root, mdir)
        if os.path.isdir(p):
            for n in sorted(os.listdir(p)):
                fp = os.path.join(p, n)
                if os.path.isfile(fp):
                    print(f"{mdir}/{n}: {classify(fp)}")
    total, count = 0, 0
    rows = []
    for dp, _, files in os.walk(root):
        for n in files:
            fp = os.path.join(dp, n)
            s = os.path.getsize(fp)
            total += s
            count += 1
            rows.append((os.path.relpath(fp, root).replace("\\", "/"), s))
    print(f"files={count} total={total / 2**30:.2f} GiB")
    if inv:
        with open(inv, "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["path", "size"])
            w.writerows(sorted(rows))
        print(f"inventory written: {inv}")
    print("RESULT:", "Preliminary validation passed" if ok else "Validation failed")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
