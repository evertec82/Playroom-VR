#ifndef EMULATOR_SRC_GRAPHICS_PRESENTATION_VRINPUT_H_
#define EMULATOR_SRC_GRAPHICS_PRESENTATION_VRINPUT_H_

#include <array>
#include <atomic>
#include <cstdint>

namespace Libs::Vr {
inline std::atomic_bool recenter_requested {false};
inline void RequestRecenter() { recenter_requested.store(true, std::memory_order_relaxed); }

// A pose in the tracking space: metres, right-handed, +y up, -z forward (the OpenXR convention).
struct VrPose {
	bool  valid          = false;
	float orientation[4] = {0.0f, 0.0f, 0.0f, 1.0f}; // x, y, z, w
	float position[3]    = {0.0f, 0.0f, 0.0f};
};

// One atomic input sample. Eye poses are relative to the head; head is in local space.
// A stereo render must keep this value until both eye images have been submitted.
struct VrFramePose {
	VrPose head;
	VrPose eyes[2];
	// Radians in OpenXR order (left, right, up, down).
	std::array<std::array<float, 4>, 2> fovs {};
	uint64_t recenter_generation = 0; // Published with the pose using the new runtime origin.
};

[[nodiscard]] VrFramePose OpenXrGetFramePose();

// One headset controller. Sticks are -1..1 with +y up, the trigger and squeeze 0..1.
struct VrControllerInput {
	bool     connected = false;
	VrPose   pose;
	uint64_t sample_time_ns      = 0;
	bool     angular_vel_valid   = false;
	float    angular_velocity[3] = {0.0f, 0.0f, 0.0f}; // rad/s in tracking space
	float    trigger             = 0.0f;
	float    squeeze             = 0.0f;
	float    stick_x             = 0.0f;
	float    stick_y             = 0.0f;
	bool     primary             = false; // X on the left controller, A on the right one.
	bool     secondary           = false; // Y on the left controller, B on the right one.
	bool     stick_click         = false;
	bool     menu                = false;
};

// Latest head pose; not valid, at the origin, while no headset session tracks the head.
[[nodiscard]] VrPose OpenXrGetHeadPose();
void OpenXrSetFlatProjection(float sx, float sy, float ox, float oy);
[[nodiscard]] VrPose OpenXrGetEyePose(int eye);

// Latest state of the left (0) or right (1) controller. While it is not connected the caller keeps
// using the keyboard or gamepad.
[[nodiscard]] VrControllerInput OpenXrGetController(int hand);

// Sets desired haptic vibration amplitude (0..1) for the left and right VR controllers.
// Applied on the OpenXR headset thread while the session has focus.
void OpenXrSetControllerHaptics(float left_amplitude, float right_amplitude);

} // namespace Libs::Vr

#endif // EMULATOR_SRC_GRAPHICS_PRESENTATION_VRINPUT_H_
