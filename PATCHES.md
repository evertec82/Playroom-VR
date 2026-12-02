# Game patches — Astro's Playroom (PPSA01325) 01.905.000

`Source/patches/PPSA01325.toml` is applied by the AnyKyty relinker (`relinker --patches`) when the game is converted:
by `Tools/build_anykyty_game.ps1` from source, or by `PlayroomNative.exe` (Convert / `--prepare`) from the release
package, which carries the same file in `runtime\patches\`. Each entry names an address (guest VA in `eboot.elf`), the
expected original bytes and the new bytes. The relinker checks the original bytes first; a mismatch stops the
conversion, so the patches only apply to version `01.905.000`. They contain no game code beyond the bytes they
replace, and the dump itself is never modified.

| Name | Address | Change | Purpose | Status |
|---|---|---|---|---|
| `timestep_call` | `0x1842e83` | `e8 28 00 00 00` → `e8 78 3c 6f 00` | `Application::Run` calls the timestep code cave instead of the one-frame function | tested |
| `timestep_cave` | `0x1f36b00` | zero tail → 96-byte cave | `dt = clamp(now − last, 1/120 s, 1/30 s)` from `sceKernelGetProcessTime` | tested |
| `timestep_getter` | `0x1b4b930` | `c5 fb 10 05 …` → `c5 fa 5a 05 …` | the 1/fps getter returns `(double)dt` | tested |
| `nan_assert_continue` | `0x19097f0` | `cd 41` → `66 90` | continue after the `!pos.IsNan()` assert's debugger break at this one site | tested; superseded by `silence_asserts` |
| `silence_asserts` | `0x1b3dd20` | `55 48 89 e5` → `31 c0 c3 90` | the assert reporter returns 0: no assert output and no debugger break at any of the 11,056 assert sites | tested |

"Tested" means used in the preliminary play sessions of 2026-11-28 (CPU Plaza, GPU Jungle, a Cooling Springs save);
it is not a full-game verification.

## Timestep (game speed)

The game advances a fixed 1/60 s per frame, so it runs in slow motion below 60 fps. The three `timestep_*` entries
make it advance by the real elapsed time. They are ported from the patch "Astro's Playroom - correct speed at any frame
rate" by yugendren ([Kestrel](https://github.com/Yugendren/Kestrel/blob/a46319947550d9351f992ab237f0254596753056/patches/PPSA01325.xml),
GPL-2.0); the upper bound of a step was lowered from 1/10 s to 1/30 s. Below 30 fps the game slows down slightly
instead of taking very large physics steps.

`timestep_cave` lives in the zero tail of the text segment (`0x1f36b00`–`0x1f38000`), which
`Tools/prepare_eboot.py` (or its C# port in the launcher) makes file-backed in the build copy of `eboot.elf` before
relinking.

## Physics asserts

In Cooling Springs some physics bodies report NaN positions and rotations every frame
(`PhysicsRigidBody.cpp:95/102/109/120`, about 1,700 asserts per second). The game's assert macro reports through
`0x1b3dd20` and, when the reporter returns non-zero, executes `int 0x41` (a debugger break) and then continues by
itself. On the PC runtime that break is fatal. `silence_asserts` makes the reporter return 0 immediately, so every
assert site continues as the game's own code intends, without the cost of formatting and logging each report.
The NaN itself comes from an entity position getter (virtual call `[rax+0x70]` in `0x10d9c50`); its root cause is
still unknown.

`Tools/find_asserts.py <eboot.elf>` lists the assert sites with their source file and line.
