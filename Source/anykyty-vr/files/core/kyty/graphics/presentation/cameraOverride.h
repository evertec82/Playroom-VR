#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdlib>
#include <cstring>

namespace Libs::Vr {
using CameraMatrix = std::array<float, 16>;

struct EyeProjection {
	float sx, sy, ox, oy;
};

[[nodiscard]] inline bool IsSupportedCameraBlockSize(size_t byte_size) noexcept {
	return byte_size == 496 || byte_size == 576;
}

inline bool GetEyeProjection(const std::array<float, 4>& angles, EyeProjection& out) {
	for (float angle: angles)
		if (!std::isfinite(angle) || std::abs(angle) >= 1.55f) return false;
	const auto [left, right, up, down] = angles;
	if (!(left < 0 && right > 0 && up > 0 && down < 0)) return false;
	const float l = std::tan(left), r = std::tan(right);
	const float u = std::tan(up), d = std::tan(down);
	out = {2 / (r - l), 2 / (u - d), (r + l) / (r - l), (u + d) / (u - d)};
	return true;
}

inline CameraMatrix CameraMultiply(const CameraMatrix& a, const CameraMatrix& b) {
	CameraMatrix out {};
	for (size_t i = 0; i < 4; ++i)
		for (size_t j = 0; j < 4; ++j)
			for (size_t k = 0; k < 4; ++k)
				out[i * 4 + j] += a[i * 4 + k] * b[k * 4 + j];
	return out;
}

inline bool CameraNear(const CameraMatrix& a, const CameraMatrix& b, float tolerance = 0.003f) {
	for (size_t i = 0; i < a.size(); ++i)
		if (!std::isfinite(a[i]) || !std::isfinite(b[i]) || std::abs(a[i] - b[i]) > tolerance)
			return false;
	return true;
}

inline bool CameraRigidInvert(const CameraMatrix& m, CameraMatrix& inv, float tolerance = 0.003f) {
	const CameraMatrix identity {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	inv = identity;
	for (size_t i = 0; i < 3; ++i)
		for (size_t j = 0; j < 3; ++j)
			inv[i * 4 + j] = m[j * 4 + i];
	for (size_t j = 0; j < 3; ++j)
		for (size_t k = 0; k < 3; ++k)
			inv[12 + j] -= m[12 + k] * inv[k * 4 + j];
	return CameraNear(CameraMultiply(m, inv), identity, tolerance);
}

inline bool RotateCameraBlock(std::array<float, 144>& data, const CameraMatrix& rotation,
                              const CameraMatrix* previous_rotation = nullptr,
                              const EyeProjection* lens = nullptr,
                              const EyeProjection* previous_lens = nullptr,
                              size_t byte_size = 576) {
	if (!IsSupportedCameraBlockSize(byte_size)) return false;
	const bool has_prev_view = byte_size >= 576;
	const auto read = [&](size_t offset) {
		CameraMatrix value {};
		std::memcpy(value.data(), data.data() + offset / sizeof(float), sizeof(value));
		return value;
	};
	const auto write = [&](size_t offset, const CameraMatrix& value) {
		std::memcpy(data.data() + offset / sizeof(float), value.data(), sizeof(value));
	};
	const CameraMatrix identity {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	const auto         view = read(64), inverse_view = read(192), inverse_proj_orig = read(256);
	auto projection = read(128);
	const float orig_p0 = projection[0];
	const float orig_p5 = projection[5];
	if (std::abs(projection[11] + 1.0f) > 0.0001f || data[108] < 320 || data[108] > 16384 ||
	    data[109] < 240 || data[109] > 16384 ||
	    !CameraNear(CameraMultiply(view, projection), read(0)) ||
	    !CameraNear(CameraMultiply(view, inverse_view), identity) ||
	    !CameraNear(CameraMultiply(projection, inverse_proj_orig), identity))
		return false;
	CameraMatrix inverse_transform {};
	if (!CameraRigidInvert(rotation, inverse_transform, 0.0001f)) return false;

	const auto previous_vp = read(320);
	CameraMatrix previous_view = has_prev_view ? read(512) : CameraMultiply(previous_vp, inverse_proj_orig);
	CameraMatrix previous_projection = projection;
	bool update_previous_vp = true;
	if (has_prev_view) {
		if (previous_rotation != nullptr) {
			CameraMatrix inverse_previous_view {};
			if (!CameraRigidInvert(previous_view, inverse_previous_view)) return false;
			previous_projection = CameraMultiply(inverse_previous_view, previous_vp);
			if (!CameraNear(previous_projection, projection, 0.05f)) return false;
		} else if (!CameraNear(CameraMultiply(previous_view, projection), previous_vp, 0.05f)) {
			return false;
		}
	} else {
		// Playroom's 496-byte CameraCB omits prevView@512. Recover previous_view from prevVP * invProj.
		CameraMatrix inverse_previous_view {};
		if (CameraRigidInvert(previous_view, inverse_previous_view, 0.05f)) {
			if (previous_rotation != nullptr) {
				previous_projection = CameraMultiply(inverse_previous_view, previous_vp);
				if (!CameraNear(previous_projection, projection, 0.05f)) {
					previous_projection = projection;
				}
			}
		} else {
			// Boot frame or hard camera cut where prevVP is zeroed/non-rigid.
			previous_view = view;
			update_previous_vp = false;
		}
	}

	// Scale clip-space X/Y consistently, including the jitter and inverse projection.
	static const float coverage = [] {
		const char* value = std::getenv("KYTY_VR_FOV_COVERAGE");
		const float parsed = value ? std::strtof(value, nullptr) : 1.0f;
		return std::isfinite(parsed) ? std::clamp(parsed, 1.0f, 2.5f) : 1.0f;
	}();
	if (lens) {
		const auto clip_remap = [&](const CameraMatrix& p, const EyeProjection& eye) {
			auto remap = identity;
			remap[0] = eye.sx / p[0];
			remap[5] = eye.sy / p[5];
			remap[12] = -eye.ox;
			remap[13] = -eye.oy;
			return remap;
		};
		if (projection[0] <= 0 || projection[5] <= 0 ||
		    previous_projection[0] <= 0 || previous_projection[5] <= 0) return false;
		const auto remap = clip_remap(projection, *lens);
		auto inverse_remap = identity;
		inverse_remap[0] = 1 / remap[0];
		inverse_remap[5] = 1 / remap[5];
		inverse_remap[12] = -remap[12] / remap[0];
		inverse_remap[13] = -remap[13] / remap[5];
		projection = CameraMultiply(projection, remap);
		previous_projection = CameraMultiply(previous_projection,
		    clip_remap(previous_projection, previous_lens ? *previous_lens : *lens));
		write(128, projection);
		write(256, CameraMultiply(inverse_remap, inverse_proj_orig));
	} else if (coverage != 1.0f) {
		auto inverse_projection = inverse_proj_orig;
		for (size_t row = 0; row < 4; ++row) {
			projection[row * 4] /= coverage;
			projection[row * 4 + 1] /= coverage;
			previous_projection[row * 4] /= coverage;
			previous_projection[row * 4 + 1] /= coverage;
		}
		for (size_t column = 0; column < 4; ++column) {
			inverse_projection[column] *= coverage;
			inverse_projection[4 + column] *= coverage;
		}
		write(128, projection);
		write(256, inverse_projection);
	}

	const auto vec3_near = [](const float* a, const float* b) {
		for (size_t i = 0; i < 3; ++i)
			if (!std::isfinite(a[i]) || !std::isfinite(b[i]) || std::abs(a[i] - b[i]) > 0.05f)
				return false;
		return true;
	};
	const bool update_pos_100 = vec3_near(&data[100], &inverse_view[12]);
	const bool update_pos_116 = vec3_near(&data[116], &inverse_view[12]);
	const bool update_frustum_112 =
	    orig_p0 > 0.0f && orig_p5 > 0.0f &&
	    std::abs(data[112] - 1.0f / orig_p5) < 0.01f &&
	    std::abs(data[113] + 1.0f / orig_p5) < 0.01f &&
	    std::abs(data[114] + 1.0f / orig_p0) < 0.01f &&
	    std::abs(data[115] - 1.0f / orig_p0) < 0.01f;

	const auto new_previous_view = CameraMultiply(previous_view,
	    previous_rotation != nullptr ? *previous_rotation : rotation);
	// Validate everything before modifying the caller's block.
	const auto new_view = CameraMultiply(view, rotation);
	write(64, new_view);
	write(0, CameraMultiply(new_view, projection));
	const auto new_inverse_view = CameraMultiply(inverse_transform, inverse_view);
	write(192, new_inverse_view);
	for (size_t i = 0; i < 3; ++i) {
		if (update_pos_100) data[100 + i] = new_inverse_view[12 + i];
		if (update_pos_116) data[116 + i] = new_inverse_view[12 + i];
	}
	if (update_frustum_112) {
		if (lens) {
			data[112] = (1.0f + lens->oy) / lens->sy;
			data[113] = (-1.0f + lens->oy) / lens->sy;
			data[114] = (-1.0f + lens->ox) / lens->sx;
			data[115] = (1.0f + lens->ox) / lens->sx;
		} else if (coverage != 1.0f) {
			data[112] *= coverage;
			data[113] *= coverage;
			data[114] *= coverage;
			data[115] *= coverage;
		}
	}
	if (has_prev_view) {
		write(512, new_previous_view);
	}
	if (update_previous_vp) {
		write(320, CameraMultiply(new_previous_view, previous_projection));
	}
	return true;
}
} // namespace Libs::Vr
