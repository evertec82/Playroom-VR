// Resolution descriptors for Astro's Playroom (PPSA01325, 01.905.000).
// Patches both UHD and HD render resolution branches so either preset or DLSS patch uses the VR eye size.
#pragma once
#if defined(_WIN32)
#include <windows.h>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <vector>

namespace Libs::Vr {
inline bool SetPlayroomEyeResolution(unsigned width, unsigned height, double scale,
                                     unsigned max_w = 0, unsigned max_h = 0,
                                     unsigned* out_render_w = nullptr, unsigned* out_render_h = nullptr) {
    auto* base = reinterpret_cast<unsigned char*>(GetModuleHandleW(nullptr));
    if (!base) return false;
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
    const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS64*>(base + dos->e_lfanew);
    const auto* sections = IMAGE_FIRST_SECTION(nt);
    const auto input = [scale](unsigned v) {
        return std::max(320u, static_cast<unsigned>(std::round(v * scale / 16.0)) * 16u);
    };
    unsigned renderW = (scale < 0.999) ? input(width) : width;
    unsigned renderH = (scale < 0.999) ? input(height) : height;
    if (max_w > 0 && renderW > max_w) {
        renderW = std::max(320u, (max_w / 16u) * 16u);
    }
    if (max_h > 0 && renderH > max_h) {
        renderH = std::max(320u, (max_h / 16u) * 16u);
    }
    if (out_render_w) *out_render_w = renderW;
    if (out_render_h) *out_render_h = renderH;

    struct Site {
        unsigned elf_va;
        unsigned char prefix[2];
        unsigned char prefix_len;
        bool is_width;
    };
    // Verified PE RVAs = elf_va + 0x10000 inside .elf0 of PPSA01325 v01.905.000.
    constexpr Site kSites[] = {
        {0x1d59e8eu, {0xbb, 0x00}, 1, false},      // mov ebx, height (UHD)
        {0x1d59e94u, {0x41, 0xbc}, 2, true},       // mov r12d, width (UHD)
        {0x1d59ea0u, {0xbb, 0x00}, 1, false},      // mov ebx, height (HD)
        {0x1d59ea6u, {0x41, 0xbc}, 2, true},       // mov r12d, width (HD)
        {0x1c2beb3u, {0x41, 0xbc}, 2, false},      // mov r12d, height (HD)
        {0x1c2beb9u, {0x41, 0xbe}, 2, true},       // mov r14d, width (HD)
        {0x1c2bec6u, {0x41, 0xbc}, 2, false},      // mov r12d, height (UHD)
        {0x1c2beccu, {0x41, 0xbe}, 2, true},       // mov r14d, width (UHD)
        {0x1c2bf81u, {0xba, 0x00}, 1, true},       // mov edx, width (HD)
        {0x1c2bf8au, {0xb9, 0x00}, 1, false},      // mov ecx, height (HD)
        {0x1c2bfe7u, {0xba, 0x00}, 1, true},       // mov edx, width (UHD)
        {0x1c2bff6u, {0xb9, 0x00}, 1, false},      // mov ecx, height (UHD)
        {0x1c2e5f9u, {0x41, 0xbe}, 2, false},      // mov r14d, height (UHD)
        {0x1c2e5feu, {0xbb, 0x00}, 1, true},       // mov ebx, width (UHD)
        {0x1c2e606u, {0x41, 0xbe}, 2, false},      // mov r14d, height (HD)
        {0x1c2e60bu, {0xbb, 0x00}, 1, true},       // mov ebx, width (HD)
    };

    const auto elf_to_host = [&](unsigned rva, unsigned size) -> unsigned char* {
        for (unsigned i = 0; i < nt->FileHeader.NumberOfSections; ++i) {
            const auto& s = sections[i];
            if (rva >= s.VirtualAddress && size <= s.Misc.VirtualSize &&
                rva - s.VirtualAddress <= s.Misc.VirtualSize - size) {
                return base + rva;
            }
        }
        return nullptr;
    };

    struct Edit { unsigned char* dest; unsigned value; };
    std::vector<Edit> edits;
    edits.reserve(std::size(kSites) + 2);
    for (const auto& site : kSites) {
        const unsigned rva = site.elf_va + 0x10000u;
        auto* pfx = elf_to_host(rva - site.prefix_len, site.prefix_len + 4u);
        if (!pfx || std::memcmp(pfx, site.prefix, site.prefix_len) != 0) return false;
        unsigned existing = 0;
        auto* dest = pfx + site.prefix_len;
        std::memcpy(&existing, dest, 4);
        if (existing < 320u || existing > 8192u) return false;
        edits.push_back({dest, site.is_width ? renderW : renderH});
    }
    // Display/VideoOut output resolution pair: movabs rax, (2160 << 32) | 3840 at ELF VA 0x183eea5.
    {
        constexpr unsigned display_rva = 0x183eea7u + 0x10000u;
        constexpr unsigned char movabs_rax[2] = {0x48, 0xb8};
        auto* pfx = elf_to_host(display_rva - 2u, 10u);
        if (!pfx || std::memcmp(pfx, movabs_rax, 2) != 0) return false;
        unsigned curW = 0, curH = 0;
        std::memcpy(&curW, pfx + 2, 4);
        std::memcpy(&curH, pfx + 6, 4);
        if (curW < 320u || curW > 8192u || curH < 240u || curH > 8192u) return false;
        edits.push_back({pfx + 2, width});
        edits.push_back({pfx + 6, height});
    }
    // Expand Playroom's parent graphics arena (0x71e00000 = 1822 MiB -> 2560/3072 MiB),
    // fixed-size render-target pool (600 MiB -> 768/960/1280 MiB), and scratch pool
    // (180 MiB -> 256/384 MiB) when VR eye resolution exceeds 4K (3840x2160).
    if (static_cast<uint64_t>(width) * height > 3840ull * 2160ull) {
        const uint64_t pixels = static_cast<uint64_t>(width) * height;
        const unsigned parentArena = pixels > 3520ull * 3248ull ? 0xc0000000u : 0xa0000000u;
        const unsigned rtPool = pixels > 3520ull * 3248ull ? 0x50000000u
                              : pixels > 3200ull * 2944ull ? 0x3c000000u
                                                           : 0x30000000u;
        const unsigned scratchPool = pixels > 3520ull * 3248ull ? 0x18000000u : 0x10000000u;
        if (auto* arenaPtr = elf_to_host(0x01f52698u, 4u)) {
            unsigned cur = 0;
            std::memcpy(&cur, arenaPtr, 4);
            if (cur == 0x71e00000u) edits.push_back({arenaPtr, parentArena});
        }
        auto patchPool = [&](unsigned elf_va, unsigned expected, unsigned replacement) {
            const unsigned rva = elf_va + 0x10000u;
            auto* pfx = elf_to_host(rva - 1u, 5u);
            if (!pfx || pfx[0] != 0xb9) return;
            unsigned cur = 0;
            std::memcpy(&cur, pfx + 1, 4);
            if (cur == expected) edits.push_back({pfx + 1, replacement});
        };
        patchPool(0x1d71675u, 0x25800000u, rtPool);      // mov ecx, 0x25800000 (600 MiB RT pool)
        patchPool(0x1d71643u, 0x0b400000u, scratchPool); // mov ecx, 0x0b400000 (180 MiB scratch pool)
    }

    SYSTEM_INFO info{};
    GetSystemInfo(&info);
    struct Page { void* address; DWORD protection; };
    std::vector<Page> pages;
    auto restore = [&]() {
        for (auto& p : pages) {
            DWORD previous = 0;
            VirtualProtect(p.address, info.dwPageSize, p.protection, &previous);
        }
    };
    for (const auto& edit : edits) {
        auto* page = reinterpret_cast<void*>(reinterpret_cast<uintptr_t>(edit.dest) &
                                             ~(uintptr_t(info.dwPageSize) - 1));
        bool found = false;
        for (const auto& p : pages) if (p.address == page) { found = true; break; }
        if (found) continue;
        DWORD old = 0;
        if (!VirtualProtect(page, info.dwPageSize, PAGE_EXECUTE_READWRITE, &old)) {
            restore();
            return false;
        }
        pages.push_back({page, old});
    }
    for (const auto& edit : edits) std::memcpy(edit.dest, &edit.value, 4);
    for (auto& p : pages) FlushInstructionCache(GetCurrentProcess(), p.address, info.dwPageSize);
    restore();
    return true;
}
} // namespace Libs::Vr
#endif
