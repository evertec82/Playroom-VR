#pragma once

#include "graphics/presentation/cameraOverride.h"
#include "graphics/presentation/vrInput.h"

#include <atomic>
#include <cstdlib>
#include <mutex>

namespace Libs::Vr {
inline std::atomic<unsigned long long> camera_frame {0};
inline bool                            FlatCameraVrEnabled() {
    static const bool enabled = [] {
        const char* p = std::getenv("KYTY_FLAT_CAMERA_VR");
        return p && p[0] == '1';
    }();
    return enabled;
}
inline bool FlatStereoEnabled() {
	static const bool enabled = [] {
		const char* p = std::getenv("KYTY_FLAT_STEREO");
		return p && p[0] == '1';
	}();
	return FlatCameraVrEnabled() && enabled;
}
inline bool SameFrameStereoEnabled() {
	static const bool enabled = [] {
		const char* p = std::getenv("KYTY_FLAT_STEREO_SAME_FRAME");
		return p && p[0] == '1';
	}();
	return FlatStereoEnabled() && enabled;
}
inline bool HeadsetProjectionEnabled() {
	static const bool enabled = [] {
		const char* value = std::getenv("ASTROHYBRID_VR_HEADSET_PROJECTION");
		return SameFrameStereoEnabled() && value && value[0] == '1' && value[1] == '\0';
	}();
	return enabled;
}
inline thread_local int camera_eye_override = -1;
class CameraEyeScope {
public:
	explicit CameraEyeScope(int eye): previous(camera_eye_override) { camera_eye_override = eye; }
	~CameraEyeScope() { camera_eye_override = previous; }
	CameraEyeScope(const CameraEyeScope&) = delete;
	CameraEyeScope& operator=(const CameraEyeScope&) = delete;
private:
	int previous;
};
inline int CameraRenderEye() {
	if (camera_eye_override >= 0) return camera_eye_override;
	if (SameFrameStereoEnabled()) return 0;
	return static_cast<int>(camera_frame.load(std::memory_order_relaxed) & 1);
}
inline CameraMatrix CameraEyeInverse(const VrPose& eye) {
	const float x = -eye.orientation[0], y = -eye.orientation[1], z = -eye.orientation[2],
	            w = eye.orientation[3];
	CameraMatrix out {1 - 2 * (y * y + z * z),
	                  2 * (x * y + z * w),
	                  2 * (x * z - y * w),
	                  0,
	                  2 * (x * y - z * w),
	                  1 - 2 * (x * x + z * z),
	                  2 * (y * z + x * w),
	                  0,
	                  2 * (x * z + y * w),
	                  2 * (y * z - x * w),
	                  1 - 2 * (x * x + y * y),
	                  0,
	                  0,
	                  0,
	                  0,
	                  1};
	for (size_t j = 0; j < 3; ++j)
		for (size_t k = 0; k < 3; ++k)
			out[12 + j] -= eye.position[k] * out[k * 4 + j];
	return out;
}
inline void AdvanceCameraFrame() {
	camera_frame.fetch_add(1, std::memory_order_relaxed);
}
inline VrFramePose camera_frame_pose;
inline VrFramePose camera_previous_pose;
inline CameraMatrix camera_previous_head {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};

struct VrCullState {
	CameraMatrix head {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	std::array<std::array<float, 4>, 2> fovs {};
	bool has_fovs = false;
	bool headset_projection = false;
	bool active = false;
};

namespace detail {
inline std::mutex& CameraTrackingMutex() {
	static std::mutex mutex;
	return mutex;
}
inline std::atomic<unsigned long long>& CameraTrackingLastFrame() {
	static std::atomic<unsigned long long> last_frame {~0ULL};
	return last_frame;
}
inline CameraMatrix& CameraTrackingHeadResult() {
	static CameraMatrix result {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	return result;
}
inline std::array<float, 4>& CameraTrackingReference() {
	static std::array<float, 4> reference {0, 0, 0, 1};
	return reference;
}
inline std::array<float, 3>& CameraTrackingReferencePos() {
	static std::array<float, 3> reference_position {};
	return reference_position;
}
inline bool& CameraTrackingHaveReference() {
	static bool have_reference = false;
	return have_reference;
}
inline uint64_t& CameraTrackingRefGeneration() {
	static uint64_t reference_generation = 0;
	return reference_generation;
}
inline CameraMatrix MakeTestHeadTransform(uint64_t frame) {
	static const float test_yaw_deg = [] {
		const char* v = std::getenv("KYTY_VR_TEST_YAW");
		return v ? std::clamp(std::strtof(v, nullptr), -180.0f, 180.0f) : 0.0f;
	}();
	static const float test_pitch_deg = [] {
		const char* v = std::getenv("KYTY_VR_TEST_PITCH");
		return v ? std::clamp(std::strtof(v, nullptr), -85.0f, 85.0f) : 0.0f;
	}();
	static const float sweep_deg = [] {
		const char* v = std::getenv("KYTY_VR_TEST_YAW_SWEEP");
		return v ? std::clamp(std::strtof(v, nullptr), 0.0f, 180.0f) : 0.0f;
	}();
	float yaw_deg = test_yaw_deg;
	if (sweep_deg > 0.0f) {
		yaw_deg += sweep_deg * std::sin(static_cast<float>(frame) * 0.04f);
	}
	if (yaw_deg == 0.0f && test_pitch_deg == 0.0f) {
		return {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	}
	constexpr float kDegToRad = 0.017453292519943295f;
	const float yaw = yaw_deg * kDegToRad;
	const float pitch = test_pitch_deg * kDegToRad;
	const float cy = std::cos(yaw), sy = std::sin(yaw);
	const float cp = std::cos(pitch), sp = std::sin(pitch);
	const CameraMatrix ry {cy, 0, sy, 0, 0, 1, 0, 0, -sy, 0, cy, 0, 0, 0, 0, 1};
	const CameraMatrix rx {1, 0, 0, 0, 0, cp, -sp, 0, 0, sp, cp, 0, 0, 0, 0, 1};
	return CameraMultiply(ry, rx);
}
inline CameraMatrix ComputeRelativeHeadTransform(const VrPose& pose,
                                                 const std::array<float, 4>& reference,
                                                 const std::array<float, 3>& reference_position) {
	std::array<float, 4> q {};
	float norm = 0;
	for (size_t i = 0; i < 4; ++i) norm += pose.orientation[i] * pose.orientation[i];
	if (!std::isfinite(norm) || norm < 0.5f || norm > 1.5f) {
		return {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	}
	norm = std::sqrt(norm);
	for (size_t i = 0; i < 4; ++i) q[i] = pose.orientation[i] / norm;
	const float ax = -q[0], ay = -q[1], az = -q[2], aw = q[3];
	const float bx = reference[0], by = reference[1], bz = reference[2], bw = reference[3];
	const float x = aw * bx + ax * bw + ay * bz - az * by;
	const float y = aw * by - ax * bz + ay * bw + az * bx;
	const float z = aw * bz + ax * by - ay * bx + az * bw;
	const float w = aw * bw - ax * bx - ay * by - az * bz;
	CameraMatrix result {1 - 2 * (y * y + z * z),
	                     2 * (x * y + z * w),
	                     2 * (x * z - y * w),
	                     0,
	                     2 * (x * y - z * w),
	                     1 - 2 * (x * x + z * z),
	                     2 * (y * z + x * w),
	                     0,
	                     2 * (x * z + y * w),
	                     2 * (y * z - x * w),
	                     1 - 2 * (x * x + y * y),
	                     0,
	                     0,
	                     0,
	                     0,
	                     1};
	const float rx = -reference[0], ry = -reference[1], rz = -reference[2], rw = reference[3];
	const CameraMatrix reference_inverse {1 - 2 * (ry * ry + rz * rz),
	                                      2 * (rx * ry + rz * rw),
	                                      2 * (rx * rz - ry * rw),
	                                      0,
	                                      2 * (rx * ry - rz * rw),
	                                      1 - 2 * (rx * rx + rz * rz),
	                                      2 * (ry * rz + rx * rw),
	                                      0,
	                                      2 * (rx * rz + ry * rw),
	                                      2 * (ry * rz - rx * rw),
	                                      1 - 2 * (rx * rx + ry * ry),
	                                      0,
	                                      0,
	                                      0,
	                                      0,
	                                      1};
	std::array<float, 3> delta {}, local {};
	float distance = 0;
	for (size_t i = 0; i < 3; ++i) {
		delta[i] = pose.position[i] - reference_position[i];
		distance += delta[i] * delta[i];
	}
	if (std::isfinite(distance) && distance < 4.0f) {
		for (size_t j = 0; j < 3; ++j)
			for (size_t k = 0; k < 3; ++k)
				local[j] += delta[k] * reference_inverse[k * 4 + j];
		for (size_t j = 0; j < 3; ++j)
			for (size_t k = 0; k < 3; ++k)
				result[12 + j] -= local[k] * result[k * 4 + j];
	}
	return result;
}
} // namespace detail

inline CameraMatrix CameraTrackingHeadTransform() {
	const auto frame = camera_frame.load(std::memory_order_relaxed);
	if (detail::CameraTrackingLastFrame().load(std::memory_order_acquire) == frame) {
		return detail::CameraTrackingHeadResult();
	}
	std::lock_guard lock(detail::CameraTrackingMutex());
	if (detail::CameraTrackingLastFrame().load(std::memory_order_relaxed) == frame) {
		return detail::CameraTrackingHeadResult();
	}
	auto& result = detail::CameraTrackingHeadResult();
	auto& reference = detail::CameraTrackingReference();
	auto& reference_position = detail::CameraTrackingReferencePos();
	auto& have_reference = detail::CameraTrackingHaveReference();
	auto& reference_generation = detail::CameraTrackingRefGeneration();
	camera_previous_head = result;
	camera_previous_pose = camera_frame_pose;
	const auto frame_pose = OpenXrGetFramePose();
	const auto& pose = frame_pose.head;
	if (!pose.valid) {
		result = detail::MakeTestHeadTransform(frame);
		detail::CameraTrackingLastFrame().store(frame, std::memory_order_release);
		return result;
	}
	std::array<float, 4> q {};
	float norm = 0;
	for (size_t i = 0; i < 4; ++i) norm += pose.orientation[i] * pose.orientation[i];
	if (!std::isfinite(norm) || norm < 0.5f || norm > 1.5f) {
		detail::CameraTrackingLastFrame().store(frame, std::memory_order_release);
		return result;
	}
	norm = std::sqrt(norm);
	for (size_t i = 0; i < 4; ++i) q[i] = pose.orientation[i] / norm;
	camera_frame_pose = frame_pose;
	const bool recentered = recenter_requested.exchange(false, std::memory_order_relaxed) ||
	                        frame_pose.recenter_generation != reference_generation;
	if (!have_reference || recentered) {
		reference = q;
		reference_generation = frame_pose.recenter_generation;
		for (size_t i = 0; i < 3; ++i) reference_position[i] = pose.position[i];
		have_reference = true;
	}
	result = detail::ComputeRelativeHeadTransform(pose, reference, reference_position);
	const auto test_rot = detail::MakeTestHeadTransform(frame);
	if (test_rot[0] != 1.0f || test_rot[5] != 1.0f || test_rot[10] != 1.0f) {
		result = CameraMultiply(result, test_rot);
	}
	if (recentered || !camera_previous_pose.head.valid) {
		camera_previous_head = result;
		camera_previous_pose = camera_frame_pose;
	}
	detail::CameraTrackingLastFrame().store(frame, std::memory_order_release);
	return result;
}

inline VrCullState GetLatestVrCullState() {
	VrCullState state {};
	if (!FlatCameraVrEnabled()) return state;
	state.active = true;
	state.headset_projection = HeadsetProjectionEnabled();
	const auto frame_pose = OpenXrGetFramePose();
	std::array<float, 4> reference {};
	std::array<float, 3> reference_pos {};
	bool have_ref = false;
	CameraMatrix latched_head {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
	{
		std::lock_guard lock(detail::CameraTrackingMutex());
		have_ref = detail::CameraTrackingHaveReference();
		reference = detail::CameraTrackingReference();
		reference_pos = detail::CameraTrackingReferencePos();
		latched_head = detail::CameraTrackingHeadResult();
	}
	if (frame_pose.head.valid && have_ref) {
		state.head = detail::ComputeRelativeHeadTransform(frame_pose.head, reference, reference_pos);
		const auto test_rot = detail::MakeTestHeadTransform(camera_frame.load(std::memory_order_relaxed));
		if (test_rot[0] != 1.0f || test_rot[5] != 1.0f || test_rot[10] != 1.0f) {
			state.head = CameraMultiply(state.head, test_rot);
		}
		EyeProjection l0 {}, l1 {};
		if (GetEyeProjection(frame_pose.fovs[0], l0) && GetEyeProjection(frame_pose.fovs[1], l1)) {
			state.fovs = frame_pose.fovs;
			state.has_fovs = true;
		}
	} else {
		state.head = latched_head;
		const auto test_rot = detail::MakeTestHeadTransform(camera_frame.load(std::memory_order_relaxed));
		if (!frame_pose.head.valid) {
			state.head = test_rot;
		}
	}
	return state;
}
struct TrackedCameraTransforms {
	CameraMatrix head, current, previous;
	uint64_t frame = ~uint64_t{0};
};

inline const TrackedCameraTransforms& CameraTrackingTransforms() {
	// The head and both runtime eye poses are latched once per guest flip.
	// Guest camera constants may still change between draws within that flip.
	static thread_local std::array<TrackedCameraTransforms, 2> transforms {};
	const auto eye = CameraRenderEye();
	auto& result = transforms[eye];
	const auto frame = camera_frame.load(std::memory_order_relaxed);
	if (result.frame == frame) return result;
	result.head = CameraTrackingHeadTransform();
	result.current = result.head;
	result.previous = camera_previous_head;
	if (FlatStereoEnabled()) {
		const auto& current = camera_frame_pose.eyes[eye];
		const auto& previous = camera_previous_pose.eyes[eye];
		if (current.valid) result.current = CameraMultiply(result.head, CameraEyeInverse(current));
		if (previous.valid) result.previous = CameraMultiply(camera_previous_head, CameraEyeInverse(previous));
	}
	result.frame = frame;
	return result;
}
} // namespace Libs::Vr
