#pragma once

#include "graphics/presentation/cameraTracking.h"

#if defined(_WIN32)
#include <windows.h>
#ifdef MemoryBarrier
#undef MemoryBarrier
#endif
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>

namespace Libs::Vr {
namespace vr_cull_detail {

using BuildFrustumFn = void(__attribute__((sysv_abi))*)(const float* vp, float* out_planes,
                                                        uint32_t* out_corners);

inline BuildFrustumFn g_orig_build_frustum = nullptr;
inline std::atomic<uint64_t> g_main_frustum_calls {0};

inline float CullMarginRadians() {
	static const float rad = [] {
		const char* v = std::getenv("KYTY_VR_CULL_MARGIN_DEG");
		const float deg = v ? std::clamp(std::strtof(v, nullptr), 0.0f, 45.0f) : 6.0f;
		return deg * 0.017453292519943295f;
	}();
	return rad;
}

inline float CullPullbackMeters() {
	static const float pullback = [] {
		const char* v = std::getenv("KYTY_VR_CULL_PULLBACK");
		const float m = v ? std::clamp(std::strtof(v, nullptr), 0.0f, 3.0f) : 0.15f;
		return std::isfinite(m) ? m : 0.15f;
	}();
	return pullback;
}

inline float FallbackCoverage() {
	static const float coverage = [] {
		const char* v = std::getenv("KYTY_VR_FOV_COVERAGE");
		const float c = v ? std::strtof(v, nullptr) : 1.35f;
		return std::isfinite(c) ? std::clamp(c, 1.0f, 2.5f) : 1.35f;
	}();
	return coverage;
}

inline bool BuildVrCullVp(const CameraMatrix& view, const CameraMatrix& proj, CameraMatrix& out_vp) {
	if (std::abs(proj[11] + 1.0f) > 0.01f || !(proj[0] > 0.0f) || !(proj[5] > 0.0f)) {
		return false;
	}
	const auto state = GetLatestVrCullState();
	if (!state.active) {
		return false;
	}
	CameraMatrix head = state.head;
	head[14] -= CullPullbackMeters();

	constexpr float kMaxHalfAngle = 82.0f * 0.017453292519943295f;
	const float     margin        = CullMarginRadians();
	std::array<float, 4> union_angles {};
	if (state.headset_projection && state.has_fovs) {
		union_angles[0] = std::max(-kMaxHalfAngle, std::min(state.fovs[0][0], state.fovs[1][0]) - margin);
		union_angles[1] = std::min(kMaxHalfAngle, std::max(state.fovs[0][1], state.fovs[1][1]) + margin);
		union_angles[2] = std::min(kMaxHalfAngle, std::max(state.fovs[0][2], state.fovs[1][2]) + margin);
		union_angles[3] = std::max(-kMaxHalfAngle, std::min(state.fovs[0][3], state.fovs[1][3]) - margin);
	} else {
		const float cov = FallbackCoverage();
		const float sx = proj[0], sy = proj[5], ox = proj[8], oy = proj[9];
		union_angles[0] = std::max(-kMaxHalfAngle, std::atan((-cov + ox) / sx) - margin);
		union_angles[1] = std::min(kMaxHalfAngle, std::atan((cov + ox) / sx) + margin);
		union_angles[2] = std::min(kMaxHalfAngle, std::atan((cov + oy) / sy) + margin);
		union_angles[3] = std::max(-kMaxHalfAngle, std::atan((-cov + oy) / sy) - margin);
	}
	EyeProjection lens {};
	if (!GetEyeProjection(union_angles, lens)) {
		return false;
	}
	const CameraMatrix identity {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	CameraMatrix remap = identity;
	remap[0]  = lens.sx / proj[0];
	remap[5]  = lens.sy / proj[5];
	remap[12] = -lens.ox;
	remap[13] = -lens.oy;

	CameraMatrix cull_proj = CameraMultiply(proj, remap);
	// Extend far plane slightly to compensate for the apex pullback so distant sky/geometry is never clipped.
	if (std::abs(cull_proj[10]) < 0.05f) {
		cull_proj[10] *= 0.5f;
	} else if (cull_proj[10] < -0.5f && cull_proj[10] > -2.0f) {
		cull_proj[10] = -1.0f + (cull_proj[10] + 1.0f) * 0.5f;
	}
	const CameraMatrix cull_view = CameraMultiply(view, head);
	out_vp                       = CameraMultiply(cull_view, cull_proj);
	return true;
}

inline void __attribute__((sysv_abi))
HookMainFrustum(const float* vp_ptr, float* out_planes, uint32_t* out_corners) {
	CameraMatrix view {}, proj {}, vp {};
	// GfxRenderContext main call (ELF 0x1d544e3): vp_ptr = r15 + 0x120, view = r15 + 0x00, proj = r15 + 0x80.
	std::memcpy(view.data(), vp_ptr - 72, sizeof(view));
	std::memcpy(proj.data(), vp_ptr - 40, sizeof(proj));
	std::memcpy(vp.data(), vp_ptr, sizeof(vp));
	CameraMatrix cull_vp {};
	if (CameraNear(CameraMultiply(view, proj), vp, 0.01f) && BuildVrCullVp(view, proj, cull_vp)) {
		const auto n = g_main_frustum_calls.fetch_add(1, std::memory_order_relaxed);
		if (n == 0) {
			std::printf("VR culling: main frustum hook active (proj[0]=%.3f proj[5]=%.3f proj[10]=%.5f proj[14]=%.5f)\n",
			            proj[0], proj[5], proj[10], proj[14]);
		}
		g_orig_build_frustum(cull_vp.data(), out_planes, out_corners);
		return;
	}
	g_orig_build_frustum(vp_ptr, out_planes, out_corners);
}

inline bool IsCommittedReadable(uintptr_t addr, size_t len) {
	MEMORY_BASIC_INFORMATION mbi {};
	if (VirtualQuery(reinterpret_cast<const void*>(addr), &mbi, sizeof(mbi)) != sizeof(mbi)) {
		return false;
	}
	if (mbi.State != MEM_COMMIT || (mbi.Protect & (PAGE_NOACCESS | PAGE_GUARD)) != 0) {
		return false;
	}
	const uintptr_t region_end = reinterpret_cast<uintptr_t>(mbi.BaseAddress) + mbi.RegionSize;
	return addr + len <= region_end;
}

inline bool WriteProtectedBytes(uintptr_t addr, const uint8_t* bytes, size_t len) {
	DWORD old_protect = 0;
	if (!VirtualProtect(reinterpret_cast<void*>(addr), len, PAGE_EXECUTE_READWRITE, &old_protect)) {
		return false;
	}
	std::memcpy(reinterpret_cast<void*>(addr), bytes, len);
	DWORD dummy = 0;
	VirtualProtect(reinterpret_cast<void*>(addr), len, old_protect, &dummy);
	FlushInstructionCache(GetCurrentProcess(), reinterpret_cast<void*>(addr), len);
	return true;
}

inline uint8_t* AllocNearTrampoline(uintptr_t base, bool& in_elf_slack) {
	in_elf_slack = false;
	const uintptr_t min_addr = 0x00010000ull;
	const uintptr_t max_addr = base + 0x78000000ull;
	uintptr_t       cursor   = min_addr;
	while (cursor < max_addr) {
		MEMORY_BASIC_INFORMATION mbi {};
		if (VirtualQuery(reinterpret_cast<const void*>(cursor), &mbi, sizeof(mbi)) != sizeof(mbi)) {
			break;
		}
		if (mbi.State == MEM_FREE && mbi.RegionSize >= 0x10000ull) {
			const uintptr_t aligned = (reinterpret_cast<uintptr_t>(mbi.BaseAddress) + 0xFFFFull) & ~0xFFFFull;
			const uintptr_t end     = reinterpret_cast<uintptr_t>(mbi.BaseAddress) + mbi.RegionSize;
			if (aligned >= min_addr && aligned + 4096 <= end && aligned < max_addr) {
				void* p = VirtualAlloc(reinterpret_cast<void*>(aligned), 4096,
				                       MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
				if (p != nullptr) {
					return static_cast<uint8_t*>(p);
				}
			}
		}
		const uintptr_t next = reinterpret_cast<uintptr_t>(mbi.BaseAddress) + mbi.RegionSize;
		if (next <= cursor) break;
		cursor = next;
	}
	// Fallback: unused page slack at the tail of .elf0 (RVA 0x1f47800).
	const uintptr_t slack = base + 0x1f47800ull;
	if (IsCommittedReadable(slack, 64)) {
		const auto* bytes = reinterpret_cast<const uint8_t*>(slack);
		bool        clean = true;
		for (size_t i = 0; i < 64; ++i) {
			if (bytes[i] != 0x00 && bytes[i] != 0xCC) {
				clean = false;
				break;
			}
		}
		if (clean) {
			in_elf_slack = true;
			return reinterpret_cast<uint8_t*>(slack);
		}
	}
	return nullptr;
}

inline uintptr_t EmitTrampoline(uint8_t*& cursor, const void* target_fn, bool protected_write) {
	const uintptr_t slot = reinterpret_cast<uintptr_t>(cursor);
	const uint64_t  addr = reinterpret_cast<uintptr_t>(target_fn);
	uint8_t         code[16];
	code[0] = 0x48;
	code[1] = 0xB8;
	std::memcpy(code + 2, &addr, sizeof(addr));
	code[10] = 0xFF;
	code[11] = 0xE0;
	code[12] = 0xCC;
	code[13] = 0xCC;
	code[14] = 0xCC;
	code[15] = 0xCC;
	if (protected_write) {
		if (!WriteProtectedBytes(slot, code, sizeof(code))) return 0;
	} else {
		std::memcpy(cursor, code, sizeof(code));
		FlushInstructionCache(GetCurrentProcess(), reinterpret_cast<void*>(slot), sizeof(code));
	}
	cursor += 16;
	return slot;
}

inline bool PatchRel32(uintptr_t site, uint8_t expected_opcode, uintptr_t expected_target,
                       uintptr_t new_target) {
	if (!IsCommittedReadable(site, 5)) return false;
	const auto* code = reinterpret_cast<const uint8_t*>(site);
	if (code[0] != expected_opcode) return false;
	int32_t old_rel = 0;
	std::memcpy(&old_rel, code + 1, sizeof(old_rel));
	if (static_cast<uintptr_t>(static_cast<intptr_t>(site + 5) + old_rel) != expected_target) {
		return false;
	}
	const int64_t delta = static_cast<int64_t>(new_target) - static_cast<int64_t>(site + 5);
	if (delta < INT32_MIN || delta > INT32_MAX) return false;
	uint8_t patch[5];
	patch[0] = expected_opcode;
	const int32_t rel32 = static_cast<int32_t>(delta);
	std::memcpy(patch + 1, &rel32, sizeof(rel32));
	return WriteProtectedBytes(site, patch, sizeof(patch));
}

} // namespace vr_cull_detail

inline void InstallVrCullingHooks() {
	if (!FlatCameraVrEnabled()) return;
	const char* env_fix = std::getenv("KYTY_VR_CULL_FIX");
	if (env_fix != nullptr && std::strcmp(env_fix, "0") == 0) {
		std::printf("VR culling: disabled by KYTY_VR_CULL_FIX=0\n");
		return;
	}
	static std::atomic_bool installed {false};
	if (installed.exchange(true)) return;

	const auto base = reinterpret_cast<uintptr_t>(GetModuleHandleW(nullptr));
	if (base == 0) return;

	// Astro's Playroom PPSA01325 01.905.000 RVAs (ELF VA + 0x10000 inside .elf0).
	constexpr uintptr_t kRvaBuildFrustum     = 0x1d7ee60ull;
	constexpr uintptr_t kRvaMainFrustumCall  = 0x1d644e3ull;
	constexpr uintptr_t kRvaIsCulledOccPlane = 0x1d7f5f0ull;

	static constexpr uint8_t kExpectedBuildFrustum[12] = {
	    0x55, 0x48, 0x89, 0xe5, 0x53, 0x48, 0x81, 0xec, 0x88, 0x00, 0x00, 0x00};

	const uintptr_t build_frustum_va = base + kRvaBuildFrustum;
	if (!vr_cull_detail::IsCommittedReadable(build_frustum_va, sizeof(kExpectedBuildFrustum)) ||
	    std::memcmp(reinterpret_cast<const void*>(build_frustum_va), kExpectedBuildFrustum,
	                sizeof(kExpectedBuildFrustum)) != 0) {
		std::printf("VR culling: Playroom executable signatures did not match; hooks skipped\n");
		return;
	}

	bool     in_elf_slack = false;
	uint8_t* tramp_page   = vr_cull_detail::AllocNearTrampoline(base, in_elf_slack);
	if (tramp_page == nullptr) {
		std::printf("VR culling: failed to allocate near trampoline; hooks skipped\n");
		return;
	}

	vr_cull_detail::g_orig_build_frustum =
	    reinterpret_cast<vr_cull_detail::BuildFrustumFn>(build_frustum_va);

	uint8_t*        cursor     = tramp_page;
	const uintptr_t tramp_main = vr_cull_detail::EmitTrampoline(
	    cursor, reinterpret_cast<const void*>(&vr_cull_detail::HookMainFrustum), in_elf_slack);
	if (!tramp_main) {
		std::printf("VR culling: failed to write trampoline; hooks skipped\n");
		return;
	}

	int patched = 0;
	if (vr_cull_detail::PatchRel32(base + kRvaMainFrustumCall, 0xE8, build_frustum_va, tramp_main)) {
		++patched;
	}

	bool occ_planes_disabled = false;
	const char* env_occ_planes = std::getenv("KYTY_VR_CULL_DISABLE_OCC_PLANES");
	if (env_occ_planes && std::strcmp(env_occ_planes, "1") == 0) {
		const uintptr_t occ_va = base + kRvaIsCulledOccPlane;
		static constexpr uint8_t kExpectedOcc[11] = {
		    0x55, 0x48, 0x89, 0xe5, 0x41, 0x57, 0x41, 0x56, 0x41, 0x54, 0x53};
		static constexpr uint8_t kPatchOcc[3] = {0x31, 0xc0, 0xc3};
		if (vr_cull_detail::IsCommittedReadable(occ_va, sizeof(kExpectedOcc)) &&
		    std::memcmp(reinterpret_cast<const void*>(occ_va), kExpectedOcc, sizeof(kExpectedOcc)) == 0) {
			occ_planes_disabled = vr_cull_detail::WriteProtectedBytes(occ_va, kPatchOcc, sizeof(kPatchOcc));
		}
	}

	std::printf("VR culling: installed %d/1 Playroom frustum hook (margin=%.1f deg, pullback=%.2f m, "
	            "occ_planes_disabled=%d)\n",
	            patched, vr_cull_detail::CullMarginRadians() / 0.017453292519943295f,
	            vr_cull_detail::CullPullbackMeters(), occ_planes_disabled ? 1 : 0);
}

} // namespace Libs::Vr
#else
namespace Libs::Vr {
inline void InstallVrCullingHooks() {}
} // namespace Libs::Vr
#endif
