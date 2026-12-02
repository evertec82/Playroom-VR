#include "graphics/presentation/openxrHeadset.h"
#include "graphics/presentation/stagingSelection.h"
#include "graphics/presentation/referenceRecenter.h"
#include "graphics/presentation/cameraTracking.h"
#include "graphics/presentation/vrCulling.h"
#include "graphics/presentation/playroomEyeResolution.h"

#include "common/emulatorConfig.h"
#include "common/logging/log.h"
#include "common/stringUtils.h"
#include "common/threads.h"
#include "graphics/host_gpu/graphicContext.h"
#include "graphics/host_gpu/renderer/render.h"
#include "graphics/host_gpu/renderer/renderContext.h"
#include "graphics/presentation/vrInput.h"
#include "graphics/presentation/stereoFrame.h"

#define XR_USE_GRAPHICS_API_VULKAN
#ifdef _WIN32
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#ifdef MemoryBarrier
#undef MemoryBarrier
#endif
#endif
#include <algorithm>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <fmt/format.h>
#include <mutex>
#include <openxr/openxr.h>
#include <openxr/openxr_platform.h>
#include <string>
#include <thread>

namespace Libs::Vr {

namespace {

using namespace Libs::Graphics;

enum Action { TRIGGER, SQUEEZE, STICK, STICK_CLICK, PRIMARY, SECONDARY, MENU, GRIP, HAPTIC, ACTION_COUNT };

constexpr struct {
	const char*  name;
	XrActionType type;
} ACTIONS[ACTION_COUNT] = {
    {"trigger", XR_ACTION_TYPE_FLOAT_INPUT},
    {"squeeze", XR_ACTION_TYPE_FLOAT_INPUT},
    {"thumbstick", XR_ACTION_TYPE_VECTOR2F_INPUT},
    {"thumbstick_click", XR_ACTION_TYPE_BOOLEAN_INPUT},
    {"primary", XR_ACTION_TYPE_BOOLEAN_INPUT},
    {"secondary", XR_ACTION_TYPE_BOOLEAN_INPUT},
    {"menu", XR_ACTION_TYPE_BOOLEAN_INPUT},
    {"grip_pose", XR_ACTION_TYPE_POSE_INPUT},
    {"haptic", XR_ACTION_TYPE_VIBRATION_OUTPUT},
};

struct ProfileSpec {
	const char* profile;
	const char* path[ACTION_COUNT][2]; // Relative to /user/hand/<side>/, or nullptr.
};

constexpr ProfileSpec INTERACTION_PROFILES[] = {
    // Quest / Rift / Link / Virtual Desktop / Steam Link
    {"/interaction_profiles/oculus/touch_controller",
     {
         {"input/trigger/value", "input/trigger/value"},
         {"input/squeeze/value", "input/squeeze/value"},
         {"input/thumbstick", "input/thumbstick"},
         {"input/thumbstick/click", "input/thumbstick/click"},
         {"input/x/click", "input/a/click"},
         {"input/y/click", "input/b/click"},
         {"input/menu/click", nullptr},
         {"input/grip/pose", "input/grip/pose"},
         {"output/haptic", "output/haptic"},
     }},
    // Valve Index Knuckles
    {"/interaction_profiles/valve/index_controller",
     {
         {"input/trigger/value", "input/trigger/value"},
         {"input/squeeze/value", "input/squeeze/value"},
         {"input/thumbstick", "input/thumbstick"},
         {"input/thumbstick/click", "input/thumbstick/click"},
         {"input/a/click", "input/a/click"},
         {"input/b/click", "input/b/click"},
         {"input/trackpad/click", nullptr},
         {"input/grip/pose", "input/grip/pose"},
         {"output/haptic", "output/haptic"},
     }},
    // Windows Mixed Reality
    {"/interaction_profiles/microsoft/motion_controller",
     {
         {"input/trigger/value", "input/trigger/value"},
         {"input/squeeze/click", "input/squeeze/click"},
         {"input/thumbstick", "input/thumbstick"},
         {"input/thumbstick/click", "input/thumbstick/click"},
         {"input/trackpad/click", "input/trackpad/click"},
         {nullptr, "input/menu/click"},
         {"input/menu/click", nullptr},
         {"input/grip/pose", "input/grip/pose"},
         {"output/haptic", "output/haptic"},
     }},
    // HTC Vive Wands
    {"/interaction_profiles/htc/vive_controller",
     {
         {"input/trigger/value", "input/trigger/value"},
         {"input/squeeze/click", "input/squeeze/click"},
         {"input/trackpad", "input/trackpad"},
         {nullptr, nullptr},
         {"input/trackpad/click", "input/trackpad/click"},
         {nullptr, "input/menu/click"},
         {"input/menu/click", nullptr},
         {"input/grip/pose", "input/grip/pose"},
         {"output/haptic", "output/haptic"},
     }},
    // Universal OpenXR fallback
    {"/interaction_profiles/khr/simple_controller",
     {
         {"input/select/click", "input/select/click"},
         {nullptr, nullptr},
         {nullptr, nullptr},
         {nullptr, nullptr},
         {nullptr, "input/menu/click"},
         {nullptr, nullptr},
         {"input/menu/click", nullptr},
         {"input/grip/pose", "input/grip/pose"},
         {"output/haptic", "output/haptic"},
     }},
};

constexpr const char* HANDS[2] = {"left", "right"};

// Eye images move from the render thread to the headset thread through these. One is being written,
// one is the latest recorded frame and one may be held by the headset thread until the GPU is done.
constexpr int STAGING_COUNT = 3;

struct Staging {
	VulkanImage image;
	vk::Extent2D content_extent {};
	uint64_t    tick = 0;
	uint64_t    sequence = 0;
	MasterSemaphore* producer = nullptr;
	XrFovf flat_fov{};
    VrPose eye_heads[2];
    XrFovf eye_fovs[2]{};
	VrPose head; // The head pose the game last read, so the picture can be placed in the world.
	bool paired = false;
	bool flat_screen = false;
	VrPose rendered_eyes[2];
};

struct State {
	XrInstance  instance    = XR_NULL_HANDLE;
	XrSystemId  system      = XR_NULL_SYSTEM_ID;
	XrSession   session     = XR_NULL_HANDLE;
	XrSpace     view_space  = XR_NULL_HANDLE;
	XrSpace     local_space = XR_NULL_HANDLE;
	XrSwapchain swapchain   = XR_NULL_HANDLE; // Two array layers, one per eye.
	std::vector<XrSwapchainImageVulkanKHR> swapchain_images;
	vk::Extent2D                           eye {};
	std::vector<std::string>               extensions[2]; // Vulkan instance and device extensions.
	PFN_xrGetVulkanGraphicsDeviceKHR       get_graphics_device = nullptr;

	GraphicContext*  graphics = nullptr;
    bool side_queue = false;
    bool dedicated_queue = false;
	std::thread      thread;
	std::atomic_bool running {false};
	bool frame_generation_layer = false;

	// Headset thread only.
	XrSessionState    session_state   = XR_SESSION_STATE_UNKNOWN;
	bool              session_running = false;
	ReferenceRecenter reference_recenter; // Headset-thread event timeline.
	uint64_t          shown_sequence  = 0;
	VrPose            shown_head;
	bool              shown_pair = false;
	bool              shown_flat_screen = false;
	vk::Extent2D      shown_extent {};
	VrPose            shown_rendered_eyes[2];
    XrFovf            shown_flat_fov{};
    VrPose shown_eye_heads[2];
    XrFovf shown_eye_fovs[2]{};
	vk::CommandPool   pool;
	vk::CommandBuffer command;
	vk::Fence         fence;
	bool              copy_pending = false; // Headset thread owns the fence and command buffer.
	bool              async_copy = true;

	std::mutex       mutex;
	std::condition_variable source_published;
	Staging          staging[STAGING_COUNT];
	int              latest    = -1;
	int              held      = -1;
	uint64_t         publication_sequence = 0;
	std::atomic<uint64_t> produced_pairs {0};

	XrActionSet action_set = XR_NULL_HANDLE;
	XrAction    actions[ACTION_COUNT] {};
	XrPath      hand_path[2] {};
	XrSpace     grip_space[2] {};
	std::atomic<float> haptic_target[2] {{0.0f}, {0.0f}};
	bool               haptic_active[2] {false, false};
	bool               controllers_logged = false;

	std::mutex        input_mutex;
	VrControllerInput input[2];
	VrPose            head;
	VrPose            last_head_read;
	uint64_t          input_recenter_generation = 0; // Protected by input_mutex.
    XrFovf            flat_fov{};
    VrPose eye_poses[2];
	std::array<std::array<float, 4>, 2> eye_fovs {};

	std::mutex        pacing_mutex;
	uint64_t          pacing_submit_count    = 0;
	uint64_t          pacing_last_submit_qpc = 0;
	uint64_t          pacing_period_ns       = 0;
	uint32_t          pacing_target_hz       = 0;
	bool              pacing_active          = false;
};

State g;

static uint64_t QueryQpcCounter() {
#ifdef _WIN32
	LARGE_INTEGER li {};
	QueryPerformanceCounter(&li);
	return static_cast<uint64_t>(li.QuadPart);
#else
	return 0;
#endif
}
static uint64_t QueryQpcFreq() {
#ifdef _WIN32
	LARGE_INTEGER li {};
	QueryPerformanceFrequency(&li);
	return static_cast<uint64_t>(li.QuadPart);
#else
	return 10000000ull;
#endif
}
Common::Mutex& XrQueueMutex() {
    return g.dedicated_queue ? g.graphics->xr_queue_mutex : g.graphics->queue_mutex;
}
vk::Queue XrQueue() {
    return g.dedicated_queue ? g.graphics->xr_queue : g.graphics->queue;
}


bool Ok(XrResult result, const char* what) {
	if (XR_SUCCEEDED(result)) {
		return true;
	}
	char text[XR_MAX_RESULT_STRING_SIZE] = {};
	xrResultToString(g.instance, result, text);
	Log::WriteToConsoleAndLog(fmt::format("OpenXR: {} failed: {}\n", what, text));
	return false;
}

// Destroying the instance also destroys the session, spaces, swapchain and actions.
void DestroyInstance(const char* reason) {
	if (reason != nullptr) {
		Log::WriteToConsoleAndLog(
		    fmt::format("OpenXR: {}; showing the eye image in the window only\n", reason));
	}
	if (g.instance != XR_NULL_HANDLE) {
		xrDestroyInstance(g.instance);
	}
	g.instance = XR_NULL_HANDLE;
	g.session  = XR_NULL_HANDLE;
	g.haptic_target[0].store(0.0f, std::memory_order_relaxed);
	g.haptic_target[1].store(0.0f, std::memory_order_relaxed);
	g.haptic_active[0]   = false;
	g.haptic_active[1]   = false;
	g.controllers_logged = false;
}

struct Access {
	vk::PipelineStageFlags2 stage;
	vk::AccessFlags2        access;
};

constexpr Access NO_ACCESS {vk::PipelineStageFlagBits2::eNone, vk::AccessFlagBits2::eNone};
constexpr Access TRANSFER {vk::PipelineStageFlagBits2::eTransfer, vk::AccessFlagBits2::eNone};
constexpr Access TRANSFER_READ {vk::PipelineStageFlagBits2::eTransfer,
                                vk::AccessFlagBits2::eTransferRead};
constexpr Access TRANSFER_WRITE {vk::PipelineStageFlagBits2::eTransfer,
                                 vk::AccessFlagBits2::eTransferWrite};
constexpr Access COLOR_ATTACHMENT {vk::PipelineStageFlagBits2::eColorAttachmentOutput,
                                   vk::AccessFlagBits2::eColorAttachmentRead |
                                       vk::AccessFlagBits2::eColorAttachmentWrite};

template <typename Command>
void Barrier(const Command& command, vk::Image image, vk::ImageLayout from, vk::ImageLayout to,
             uint32_t layers, Access src, Access dst) {
	vk::ImageMemoryBarrier2 barrier {};
	barrier.srcStageMask        = src.stage;
	barrier.srcAccessMask       = src.access;
	barrier.dstStageMask        = dst.stage;
	barrier.dstAccessMask       = dst.access;
	barrier.oldLayout           = from;
	barrier.newLayout           = to;
	barrier.srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
	barrier.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
	barrier.image               = image;
	barrier.subresourceRange    = {vk::ImageAspectFlagBits::eColor, 0, 1, 0, layers};
	vk::DependencyInfo dependency {};
	dependency.imageMemoryBarrierCount = 1;
	dependency.pImageMemoryBarriers    = &barrier;
	command.pipelineBarrier2(dependency);
}

XrQuaternionf Multiply(const XrQuaternionf& a, const XrQuaternionf& b) {
	return {a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
	        a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
	        a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
	        a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z};
}

XrVector3f Rotate(const XrQuaternionf& q, const XrVector3f& v) {
	const XrVector3f t {2.0f * (q.y * v.z - q.z * v.y), 2.0f * (q.z * v.x - q.x * v.z),
	                    2.0f * (q.x * v.y - q.y * v.x)};
	return {v.x + q.w * t.x + (q.y * t.z - q.z * t.y), v.y + q.w * t.y + (q.z * t.x - q.x * t.z),
	        v.z + q.w * t.z + (q.x * t.y - q.y * t.x)};
}

VrPose Locate(XrSpace space, XrTime time, VrControllerInput* vel_out = nullptr) {
	VrPose          pose;
	XrSpaceVelocity velocity {XR_TYPE_SPACE_VELOCITY};
	XrSpaceLocation location {XR_TYPE_SPACE_LOCATION};
	if (vel_out != nullptr) {
		location.next = &velocity;
	}
	if (XR_SUCCEEDED(xrLocateSpace(space, g.local_space, time, &location)) &&
	    (location.locationFlags & XR_SPACE_LOCATION_ORIENTATION_VALID_BIT) != 0) {
		const auto& [q, p] = location.pose;
		pose               = {true, {q.x, q.y, q.z, q.w}, {p.x, p.y, p.z}};
		if (vel_out != nullptr &&
		    (velocity.velocityFlags & XR_SPACE_VELOCITY_ANGULAR_VALID_BIT) != 0) {
			vel_out->angular_vel_valid   = true;
			vel_out->angular_velocity[0] = velocity.angularVelocity.x;
			vel_out->angular_velocity[1] = velocity.angularVelocity.y;
			vel_out->angular_velocity[2] = velocity.angularVelocity.z;
		}
	}
	return pose;
}

// The swapchain stores the eyes in a gamma-encoded format, so a raw copy of the display-encoded
// game image comes out right. Staging uses the same layout with UNORM, which a blit writes from the
// raw UNORM or float presentation frame without conversion.
bool CreateSwapchain() {
	uint32_t count = 0;
	xrEnumerateSwapchainFormats(g.session, 0, &count, nullptr);
	std::vector<int64_t> formats(count);
	xrEnumerateSwapchainFormats(g.session, count, &count, formats.data());
	constexpr std::pair<vk::Format, vk::Format> candidates[] = {
	    {vk::Format::eR8G8B8A8Srgb, vk::Format::eR8G8B8A8Unorm},
	    {vk::Format::eB8G8R8A8Srgb, vk::Format::eB8G8R8A8Unorm},
	    {vk::Format::eR8G8B8A8Unorm, vk::Format::eR8G8B8A8Unorm},
	    {vk::Format::eB8G8R8A8Unorm, vk::Format::eB8G8R8A8Unorm},
	};
	const auto* format =
	    std::find_if(std::begin(candidates), std::end(candidates), [&](const auto& c) {
		    return std::find(formats.begin(), formats.end(), static_cast<int64_t>(c.first)) !=
			       formats.end();
	    });
	if (format == std::end(candidates)) {
		return false;
	}
	XrSwapchainCreateInfo info {XR_TYPE_SWAPCHAIN_CREATE_INFO};
	info.usageFlags = XR_SWAPCHAIN_USAGE_COLOR_ATTACHMENT_BIT | XR_SWAPCHAIN_USAGE_TRANSFER_DST_BIT;
	info.format     = static_cast<int64_t>(format->first);
	info.sampleCount = 1;
	info.width       = g.eye.width;
	info.height      = g.eye.height;
	info.faceCount   = 1;
	info.arraySize   = 2;
	info.mipCount    = 1;
	if (!Ok(xrCreateSwapchain(g.session, &info, &g.swapchain), "xrCreateSwapchain")) {
		return false;
	}
	xrEnumerateSwapchainImages(g.swapchain, 0, &count, nullptr);
	g.swapchain_images.assign(count, {XR_TYPE_SWAPCHAIN_IMAGE_VULKAN_KHR});
	xrEnumerateSwapchainImages(
	    g.swapchain, count, &count,
	    reinterpret_cast<XrSwapchainImageBaseHeader*>(g.swapchain_images.data()));

	vk::ImageCreateInfo staging {};
	staging.imageType   = vk::ImageType::e2D;
	staging.format      = format->second;
	staging.extent      = vk::Extent3D {g.eye.width * 2, g.eye.height, 1};
	staging.mipLevels   = 1;
	staging.arrayLayers = 1;
	staging.samples     = vk::SampleCountFlagBits::e1;
	staging.tiling      = vk::ImageTiling::eOptimal;
	staging.usage = vk::ImageUsageFlagBits::eTransferSrc | vk::ImageUsageFlagBits::eTransferDst;
	for (auto& slot: g.staging) {
		if (!g.graphics->CreateImage(staging, slot.image)) {
			return false;
		}
	}
	Log::WriteToConsoleAndLog(fmt::format("OpenXR: eye swapchain {}x{} {}\n", g.eye.width,
	                                      g.eye.height, vk::to_string(format->first)));
	return true;
}

bool CreateInput() {
	XrActionSetCreateInfo set {XR_TYPE_ACTION_SET_CREATE_INFO};
	std::strcpy(set.actionSetName, "gameplay");
	std::strcpy(set.localizedActionSetName, "Gameplay");
	if (!Ok(xrCreateActionSet(g.instance, &set, &g.action_set), "xrCreateActionSet")) {
		return false;
	}
	for (int hand = 0; hand < 2; hand++) {
		xrStringToPath(g.instance, fmt::format("/user/hand/{}", HANDS[hand]).c_str(),
		               &g.hand_path[hand]);
	}
	for (int i = 0; i < ACTION_COUNT; i++) {
		XrActionCreateInfo info {XR_TYPE_ACTION_CREATE_INFO};
		info.actionType          = ACTIONS[i].type;
		info.countSubactionPaths = 2;
		info.subactionPaths      = g.hand_path;
		std::strcpy(info.actionName, ACTIONS[i].name);
		std::strcpy(info.localizedActionName, ACTIONS[i].name);
		if (!Ok(xrCreateAction(g.action_set, &info, &g.actions[i]), "xrCreateAction")) {
			return false;
		}
	}
	int suggested_profiles = 0;
	for (const auto& spec : INTERACTION_PROFILES) {
		std::vector<XrActionSuggestedBinding> bindings;
		for (int i = 0; i < ACTION_COUNT; i++) {
			for (int hand = 0; hand < 2; hand++) {
				if (spec.path[i][hand] != nullptr) {
					XrPath path = XR_NULL_PATH;
					if (XR_SUCCEEDED(xrStringToPath(
					        g.instance,
					        fmt::format("/user/hand/{}/{}", HANDS[hand], spec.path[i][hand]).c_str(),
					        &path))) {
						bindings.push_back({g.actions[i], path});
					}
				}
			}
		}
		XrInteractionProfileSuggestedBinding suggested {XR_TYPE_INTERACTION_PROFILE_SUGGESTED_BINDING};
		if (!XR_SUCCEEDED(xrStringToPath(g.instance, spec.profile, &suggested.interactionProfile))) {
			continue;
		}
		suggested.countSuggestedBindings = static_cast<uint32_t>(bindings.size());
		suggested.suggestedBindings      = bindings.data();
		const XrResult result = xrSuggestInteractionProfileBindings(g.instance, &suggested);
		if (XR_SUCCEEDED(result)) {
			++suggested_profiles;
		} else {
			char text[XR_MAX_RESULT_STRING_SIZE] = {};
			xrResultToString(g.instance, result, text);
			Log::WriteToConsoleAndLog(
			    fmt::format("OpenXR: skipping profile '{}': {}\n", spec.profile, text));
		}
	}
	if (suggested_profiles == 0) {
		Log::WriteToConsoleAndLog("OpenXR: no controller interaction profiles accepted\n");
		return false;
	}
	XrSessionActionSetsAttachInfo attach {XR_TYPE_SESSION_ACTION_SETS_ATTACH_INFO};
	attach.countActionSets = 1;
	attach.actionSets      = &g.action_set;
	if (!Ok(xrAttachSessionActionSets(g.session, &attach), "attach action sets")) {
		return false;
	}
	for (int hand = 0; hand < 2; hand++) {
		XrActionSpaceCreateInfo space {XR_TYPE_ACTION_SPACE_CREATE_INFO};
		space.action            = g.actions[GRIP];
		space.subactionPath     = g.hand_path[hand];
		space.poseInActionSpace = {{0, 0, 0, 1}, {0, 0, 0}};
		if (!Ok(xrCreateActionSpace(g.session, &space, &g.grip_space[hand]), "grip space")) {
			return false;
		}
	}
	Log::WriteToConsoleAndLog(
	    fmt::format("OpenXR: controller input ready ({} profiles bound)\n", suggested_profiles));
	return true;
}

// The head is tracked while the frame loop runs; the controllers only while the session has focus.
void PollInput(XrTime time) {
	const auto        head = Locate(g.view_space, time);
    VrPose eye_poses[2];
	std::array<std::array<float, 4>, 2> eye_fovs {};
    XrViewLocateInfo eye_locate{XR_TYPE_VIEW_LOCATE_INFO};
    eye_locate.viewConfigurationType=XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
    eye_locate.displayTime=time; eye_locate.space=g.view_space;
    XrViewState eye_state{XR_TYPE_VIEW_STATE};
    XrView eye_views[2]{{XR_TYPE_VIEW},{XR_TYPE_VIEW}}; uint32_t eye_count=0;
    if(XR_SUCCEEDED(xrLocateViews(g.session,&eye_locate,&eye_state,2,&eye_count,eye_views)) &&
       eye_count==2 && (eye_state.viewStateFlags & XR_VIEW_STATE_POSITION_VALID_BIT) &&
       (eye_state.viewStateFlags & XR_VIEW_STATE_ORIENTATION_VALID_BIT)) {
        for(int i=0;i<2;++i){const auto& p=eye_views[i].pose;
            eye_poses[i]={true,{p.orientation.x,p.orientation.y,p.orientation.z,p.orientation.w},
                              {p.position.x,p.position.y,p.position.z}};
			const auto& fov = eye_views[i].fov;
			eye_fovs[i] = {fov.angleLeft, fov.angleRight, fov.angleUp, fov.angleDown};
		}
    }
	VrControllerInput input[2];
	XrActiveActionSet active {g.action_set, XR_NULL_PATH};
	XrActionsSyncInfo sync {XR_TYPE_ACTIONS_SYNC_INFO};
	sync.countActiveActionSets = 1;
	sync.activeActionSets      = &active;
	if (g.action_set != XR_NULL_HANDLE && g.session_state == XR_SESSION_STATE_FOCUSED &&
	    XR_SUCCEEDED(xrSyncActions(g.session, &sync))) {
		for (int hand = 0; hand < 2; hand++) {
			const auto get = [&](Action action, auto read, auto state) {
				XrActionStateGetInfo info {XR_TYPE_ACTION_STATE_GET_INFO};
				info.action        = g.actions[action];
				info.subactionPath = g.hand_path[hand];
				read(g.session, &info, &state);
				return state;
			};
			const auto trigger_state = get(TRIGGER, xrGetActionStateFloat,
			                               XrActionStateFloat {XR_TYPE_ACTION_STATE_FLOAT});
			const auto squeeze_state = get(SQUEEZE, xrGetActionStateFloat,
			                               XrActionStateFloat {XR_TYPE_ACTION_STATE_FLOAT});
			const auto primary_state = get(PRIMARY, xrGetActionStateBoolean,
			                               XrActionStateBoolean {XR_TYPE_ACTION_STATE_BOOLEAN});
			const auto flag = [&](Action action) {
				return get(action, xrGetActionStateBoolean,
				           XrActionStateBoolean {XR_TYPE_ACTION_STATE_BOOLEAN})
				           .currentState == XR_TRUE;
			};
			const auto stick = get(STICK, xrGetActionStateVector2f,
			                       XrActionStateVector2f {XR_TYPE_ACTION_STATE_VECTOR2F});
			const auto grip_state = get(GRIP, xrGetActionStatePose,
			                            XrActionStatePose {XR_TYPE_ACTION_STATE_POSE});
			auto&      out   = input[hand];
			out.trigger      = trigger_state.currentState;
			out.squeeze      = squeeze_state.currentState;
			out.stick_x      = stick.currentState.x;
			out.stick_y      = stick.currentState.y;
			out.stick_click  = flag(STICK_CLICK);
			out.primary        = primary_state.currentState == XR_TRUE;
			out.secondary      = flag(SECONDARY);
			out.menu           = flag(MENU);
			out.sample_time_ns = static_cast<uint64_t>(time);
			out.pose           = Locate(g.grip_space[hand], time, &out);
			out.connected = grip_state.isActive == XR_TRUE || stick.isActive == XR_TRUE ||
			                trigger_state.isActive == XR_TRUE || primary_state.isActive == XR_TRUE;

			const float amp = std::clamp(g.haptic_target[hand].load(std::memory_order_relaxed), 0.0f, 1.0f);
			XrHapticActionInfo hinfo {XR_TYPE_HAPTIC_ACTION_INFO};
			hinfo.action        = g.actions[HAPTIC];
			hinfo.subactionPath = g.hand_path[hand];
			if (amp > 0.01f && out.connected) {
				XrHapticVibration vib {XR_TYPE_HAPTIC_VIBRATION};
				vib.duration  = 50'000'000LL;
				vib.frequency = XR_FREQUENCY_UNSPECIFIED;
				vib.amplitude = amp;
				(void)xrApplyHapticFeedback(g.session, &hinfo,
				                            reinterpret_cast<const XrHapticBaseHeader*>(&vib));
				g.haptic_active[hand] = true;
			} else if (g.haptic_active[hand]) {
				(void)xrStopHapticFeedback(g.session, &hinfo);
				g.haptic_active[hand] = false;
			}
		}
		if (!g.controllers_logged && (input[0].connected || input[1].connected)) {
			g.controllers_logged = true;
			Log::WriteToConsoleAndLog(fmt::format(
			    "OpenXR: VR controllers connected (left={}, right={})\n",
			    input[0].connected ? "yes" : "no", input[1].connected ? "yes" : "no"));
		}
	}
	std::lock_guard lock(g.input_mutex);
	g.head     = head;
	g.input_recenter_generation = g.reference_recenter.Publish(time, head.valid);
    g.eye_poses[0]=eye_poses[0];g.eye_poses[1]=eye_poses[1];
	g.eye_fovs = eye_fovs;
	g.input[0] = input[0];
	g.input[1] = input[1];
}

void HandleEvents() {
	for (XrEventDataBuffer event {XR_TYPE_EVENT_DATA_BUFFER};
	     xrPollEvent(g.instance, &event) == XR_SUCCESS; event = {XR_TYPE_EVENT_DATA_BUFFER}) {
		if (event.type == XR_TYPE_EVENT_DATA_INSTANCE_LOSS_PENDING) {
			g.running = false;
			continue;
		}
		if (event.type == XR_TYPE_EVENT_DATA_REFERENCE_SPACE_CHANGE_PENDING) {
			const auto& change = reinterpret_cast<const XrEventDataReferenceSpaceChangePending&>(event);
			if (change.session == g.session && change.referenceSpaceType == XR_REFERENCE_SPACE_TYPE_LOCAL) {
				g.reference_recenter.Schedule(change.changeTime);
				LOGF("OpenXR: system recenter scheduled at %lld\n", static_cast<long long>(change.changeTime));
			}
			continue;
		}
		if (event.type != XR_TYPE_EVENT_DATA_SESSION_STATE_CHANGED) {
			continue;
		}
		g.session_state = reinterpret_cast<const XrEventDataSessionStateChanged&>(event).state;
		LOGF("OpenXR: session state %d\n", static_cast<int>(g.session_state));
		switch (g.session_state) {
			case XR_SESSION_STATE_READY: {
				XrSessionBeginInfo begin {XR_TYPE_SESSION_BEGIN_INFO};
				begin.primaryViewConfigurationType = XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
				g.session_running = Ok(xrBeginSession(g.session, &begin), "xrBeginSession");
				break;
			}
			case XR_SESSION_STATE_STOPPING: {
				xrEndSession(g.session);
				g.session_running = false;
				std::lock_guard lock(g.input_mutex);
				g.head     = {};
				g.input[0] = {};
				g.input[1] = {};
				break;
			}
			case XR_SESSION_STATE_EXITING:
			case XR_SESSION_STATE_LOSS_PENDING: g.running = false; break;
			default: break;
		}
	}
}

bool CopyToSwapchain(const Staging& staging, MasterSemaphore& producer) {
	uint32_t                    image = 0;
	XrSwapchainImageAcquireInfo acquire {XR_TYPE_SWAPCHAIN_IMAGE_ACQUIRE_INFO};
	{
		Common::LockGuard queue_lock(XrQueueMutex());
		if (!Ok(xrAcquireSwapchainImage(g.swapchain, &acquire, &image), "acquire")) {
			return false;
		}
	}
	XrSwapchainImageWaitInfo wait {XR_TYPE_SWAPCHAIN_IMAGE_WAIT_INFO};
	wait.timeout = XR_INFINITE_DURATION;
	bool copied  = Ok(xrWaitSwapchainImage(g.swapchain, &wait), "wait swapchain image");
	if (copied) {
		const auto target = g.swapchain_images[image].image;
		(void)g.command.reset();
		vk::CommandBufferBeginInfo begin {};
		begin.flags = vk::CommandBufferUsageFlagBits::eOneTimeSubmit;
		(void)g.command.begin(&begin);
		const uint32_t layers = staging.flat_screen ? 1 : 2;
		Barrier(g.command, target, vk::ImageLayout::eUndefined,
		        vk::ImageLayout::eTransferDstOptimal, 2, NO_ACCESS, TRANSFER_WRITE);
		vk::ImageCopy copies[2] {};
		for (uint32_t eye = 0; eye < layers; eye++) {
			copies[eye].srcSubresource = {vk::ImageAspectFlagBits::eColor, 0, 0, 1};
			copies[eye].srcOffset = vk::Offset3D {static_cast<int32_t>(eye * g.eye.width), 0, 0};
			copies[eye].dstSubresource = {vk::ImageAspectFlagBits::eColor, 0, eye, 1};
			copies[eye].extent = vk::Extent3D {staging.content_extent.width, staging.content_extent.height, 1};
		}
		g.command.copyImage(staging.image.image, vk::ImageLayout::eTransferSrcOptimal, target,
		                    vk::ImageLayout::eTransferDstOptimal, layers, copies);
		Barrier(g.command, target, vk::ImageLayout::eTransferDstOptimal,
		        vk::ImageLayout::eColorAttachmentOptimal, 2, TRANSFER_WRITE, COLOR_ATTACHMENT);
		(void)g.command.end();
		vk::SubmitInfo submit {};
		submit.commandBufferCount = 1;
		submit.pCommandBuffers    = &g.command;
        const auto producer_handle=producer.Handle();
        const vk::PipelineStageFlags wait_stage=vk::PipelineStageFlagBits::eTransfer;
        const vk::TimelineSemaphoreSubmitInfo timeline{
            .waitSemaphoreValueCount=1,.pWaitSemaphoreValues=&staging.tick};
        submit.pNext=&timeline;
        submit.waitSemaphoreCount=1;
        submit.pWaitSemaphores=&producer_handle;
        submit.pWaitDstStageMask=&wait_stage;
		(void)g.graphics->device.resetFences(1, &g.fence);
		vk::Result result {};
		{
			Common::LockGuard queue_lock(XrQueueMutex());
			result = XrQueue().submit(1, &submit, g.fence);
		}
		copied = result == vk::Result::eSuccess;
		// The copy and final layout transition are submitted on the Vulkan queue
		// bound to this XR session. Keep our source and command buffer pinned
		// until the fence signals, while the runtime schedules presentation.
		g.copy_pending = copied;
		if (copied && !g.async_copy) {
			copied = g.graphics->device.waitForFences(1, &g.fence, VK_TRUE, UINT64_MAX) ==
			         vk::Result::eSuccess;
			g.copy_pending = !copied;
		}
	}
	XrSwapchainImageReleaseInfo release {XR_TYPE_SWAPCHAIN_IMAGE_RELEASE_INFO};
	Common::LockGuard           queue_lock(XrQueueMutex());
	return Ok(xrReleaseSwapchainImage(g.swapchain, &release), "release") && copied;
}

bool RetireSwapchainCopy() {
	if (!g.copy_pending) return true;
	const auto status = g.graphics->device.getFenceStatus(g.fence);
	if (status == vk::Result::eNotReady) return false;
	if (status != vk::Result::eSuccess) {
		Log::WriteToConsoleAndLog(fmt::format("OpenXR: headset copy fence failed: {}\n", vk::to_string(status)));
		g.running = false;
		return false;
	}
	std::lock_guard lock(g.mutex);
	g.held = -1;
	g.copy_pending = false;
	return true;
}

// Prefer the newest finished pair. Pin a pending source when the producer is ahead.
bool UpdateSwapchain() {
	if (!RetireSwapchainCopy()) return g.shown_sequence != 0;
	int              index     = -1;
	MasterSemaphore* semaphore = nullptr;
	{
		std::lock_guard lock(g.mutex);
		if (g.latest < 0 || g.staging[g.latest].sequence <= g.shown_sequence) return g.shown_sequence != 0;
		auto& latest = g.staging[g.latest];
		if (!latest.producer->IsFree(latest.tick)) semaphore = latest.producer;
	}
	// Driver calls stay outside the lock shared with the guest render thread.
	if (semaphore) semaphore->Refresh();
	{
		std::lock_guard lock(g.mutex);
		g.held = SelectSource(g.staging, g.held, g.shown_sequence);
		index = g.held;
	}
	if (index >= 0) {
		const auto& slot = g.staging[index];
		if (slot.producer != semaphore && !slot.producer->IsFree(slot.tick)) slot.producer->Refresh();
		if (slot.producer->IsFree(slot.tick)) {
			if (CopyToSwapchain(slot, *slot.producer)) {
				g.shown_extent = slot.content_extent;
				g.shown_sequence = slot.sequence;
				g.shown_head = slot.head;
				g.shown_pair = slot.paired;
				g.shown_flat_screen = slot.flat_screen;
				for (int eye = 0; eye < 2; ++eye)
					g.shown_rendered_eyes[eye] = slot.rendered_eyes[eye];
                g.shown_flat_fov = slot.flat_fov;
                for(int i=0;i<2;++i){g.shown_eye_heads[i]=slot.eye_heads[i];g.shown_eye_fovs[i]=slot.eye_fovs[i];}
			}
			if (!g.copy_pending) {
				std::lock_guard lock(g.mutex);
				g.held = -1;
			}
		}
	}
	return g.shown_sequence != 0;
}

// The game drew the picture for the head pose it read, so it is placed in the world at that pose
// and the runtime reprojects it as the head moves. Eye offsets come from the runtime.
void PlaceViews(XrTime time, XrCompositionLayerProjection& layer,
                XrCompositionLayerProjectionView (&views)[2]) {
	XrViewLocateInfo locate {XR_TYPE_VIEW_LOCATE_INFO};
	locate.viewConfigurationType = XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
	locate.displayTime           = time;
	locate.space                 = g.view_space;
	XrViewState state {XR_TYPE_VIEW_STATE};
	XrView      located[2] {{XR_TYPE_VIEW}, {XR_TYPE_VIEW}};
	uint32_t    count = 0;
	const bool  valid =
	    !g.shown_pair && XR_SUCCEEDED(xrLocateViews(g.session, &locate, &state, 2, &count, located)) &&
	    (state.viewStateFlags & XR_VIEW_STATE_POSITION_VALID_BIT) != 0;
	const auto&         head = g.shown_head;
	// The outer side of each eye is its temporal side: left for the left eye.
	constexpr float kFovTanOut = 1.4281480312f;
	constexpr float kFovTanIn = 0.9163311720f;
	constexpr float kFovTanTop = 1.2437491417f;
	constexpr float kFovTanBottom = 1.2437491417f;
	constexpr float kEyeOffsetM = 63.0f / 2000.0f;
	const float out    = std::atan(kFovTanOut);
	const float in     = std::atan(kFovTanIn);
	const float top    = std::atan(kFovTanTop);
	const float bottom = std::atan(kFovTanBottom);
	for (int eye = 0; eye < 2; eye++) {
		const float side = eye == 0 ? -kEyeOffsetM : kEyeOffsetM;
		auto&       view = views[eye];
		view.pose        = valid ? located[eye].pose : XrPosef {{0, 0, 0, 1}, {side, 0, 0}};
		if (g.shown_pair) {
			const auto& rendered = g.shown_rendered_eyes[eye];
			view.pose = {{rendered.orientation[0], rendered.orientation[1],
			              rendered.orientation[2], rendered.orientation[3]},
			             {rendered.position[0], rendered.position[1], rendered.position[2]}};
		}
		if (head.valid) {
			const auto& eye_head = FlatStereoEnabled() ? g.shown_eye_heads[eye] : head;
            const XrQuaternionf eye_head_q{eye_head.orientation[0],eye_head.orientation[1],eye_head.orientation[2],eye_head.orientation[3]};
            const XrVector3f eye_head_p{eye_head.position[0],eye_head.position[1],eye_head.position[2]};
            const auto offset     = Rotate(eye_head_q, view.pose.position);
			view.pose.position    = {eye_head_p.x + offset.x, eye_head_p.y + offset.y, eye_head_p.z + offset.z};
			view.pose.orientation = Multiply(eye_head_q, view.pose.orientation);
		}
		view.fov                = {eye == 0 ? -out : -in, eye == 0 ? in : out, top, -bottom};
        if (FlatCameraVrEnabled() && g.shown_flat_fov.angleRight > 0)
            view.fov = g.shown_flat_fov;
        if(FlatStereoEnabled() && g.shown_eye_fovs[eye].angleRight>0) view.fov=g.shown_eye_fovs[eye];
		view.subImage.swapchain = g.swapchain;
		view.subImage.imageRect = {
		    {0, 0}, {static_cast<int32_t>(g.shown_extent.width), static_cast<int32_t>(g.shown_extent.height)}};
		view.subImage.imageArrayIndex = static_cast<uint32_t>(eye);
	}
	layer.space     = head.valid ? g.local_space : g.view_space;
	layer.viewCount = 2;
	layer.views     = views;
}

void ThreadMain() {
	struct Timing {
		double total = 0, maximum = 0;
		uint64_t count = 0;
		void Add(std::chrono::steady_clock::time_point start) {
			const double ms = std::chrono::duration<double, std::milli>(
			    std::chrono::steady_clock::now() - start).count();
			total += ms; maximum = std::max(maximum, ms); ++count;
		}
		double Mean() const { return count ? total / count : 0; }
	};
	std::array<Timing, 4> timings; // Runtime wait, source readiness, image copy, layer submission.
	auto report_time = std::chrono::steady_clock::now();
	uint64_t fresh_pairs = 0, repeated_sources = 0, submissions = 0;
	uint64_t copies_still_pending = 0;
	uint64_t last_submitted = 0;
	XrTime last_fresh_display_time = 0;
	XrTime last_submit_display_time = 0;
	std::array<uint64_t, 8> submit_deltas_ns {};
	size_t submit_delta_count = 0;
	std::vector<double> pair_intervals_ms;
	pair_intervals_ms.reserve(1500);
	auto previous_produced = g.produced_pairs.load(std::memory_order_relaxed);
	while (g.running) {
		HandleEvents();
		XrFrameWaitInfo wait {XR_TYPE_FRAME_WAIT_INFO};
		XrFrameState    frame {XR_TYPE_FRAME_STATE};
		const auto wait_start = std::chrono::steady_clock::now();
		if (!g.session_running || !Ok(xrWaitFrame(g.session, &wait, &frame), "xrWaitFrame")) {
			last_fresh_display_time = 0;
			last_submit_display_time = 0;
			{
				std::lock_guard pacing_lock(g.pacing_mutex);
				g.pacing_active = false;
			}
			std::this_thread::sleep_for(std::chrono::milliseconds(50));
			continue;
		}
		timings[0].Add(wait_start);
		if (!frame.shouldRender) last_fresh_display_time = 0;
		const auto ready_start = std::chrono::steady_clock::now();
		const bool copy_ready = RetireSwapchainCopy();
		if (!copy_ready && frame.shouldRender) ++copies_still_pending;
		if (g.frame_generation_layer && frame.shouldRender && g.shown_pair && !g.shown_flat_screen &&
		    copy_ready) {
			// Let the runtime's pacing wait overlap the source GPU work first.
			// With OFXR, xrWaitFrame returns immediately (~0.01 ms) and xrEndFrame paces
			// for the remainder of the 22.2 ms (45 Hz) / 27.8 ms (36 Hz) submission period.
			// Giving an in-flight stereo pair up to KYTY_VR_SOURCE_WAIT_MS (default 8 ms,
			// was 2 ms) lets nearly-ready frames land in the current slot while xrEndFrame
			// absorbs the wait, cutting repeated-source double-frame judder spikes.
			static const int64_t wait_ms = [] {
				const char* v = std::getenv("KYTY_VR_SOURCE_WAIT_MS");
				if (!v || !*v) return int64_t{8};
				char* end = nullptr;
				const long long parsed = std::strtoll(v, &end, 10);
				if (end == v) return int64_t{8};
				return std::clamp<int64_t>(parsed, 0, 16);
			}();
			const auto deadline = ready_start + std::chrono::milliseconds(wait_ms);
			std::unique_lock lock(g.mutex);
			g.source_published.wait_until(lock, deadline, [&] {
				return !g.running || g.held >= 0 ||
				       (g.latest >= 0 && g.staging[g.latest].sequence > g.shown_sequence);
			});
			if (!g.running) break;
			g.held = SelectSource(g.staging, g.held, g.shown_sequence);
			if (g.held >= 0) {
				const auto tick = g.staging[g.held].tick;
				auto* producer = g.staging[g.held].producer;
				lock.unlock();
				const auto remaining = std::chrono::duration_cast<std::chrono::nanoseconds>(
				    deadline - std::chrono::steady_clock::now()).count();
				if (remaining > 0 && !producer->IsFree(tick)) {
					const auto handle = producer->Handle();
					const vk::SemaphoreWaitInfo info{.semaphoreCount = 1, .pSemaphores = &handle, .pValues = &tick};
					const auto result = g.graphics->device.waitSemaphores(&info, static_cast<uint64_t>(remaining));
					if (result == vk::Result::eSuccess) {
						producer->Refresh();
					} else if (result != vk::Result::eTimeout) {
						Log::WriteToConsoleAndLog(fmt::format("OpenXR: source timeline wait failed: {}\n", vk::to_string(result)));
						g.running = false;
						break;
					}
				}
			}
		}
		timings[1].Add(ready_start);
		PollInput(frame.predictedDisplayTime);
		XrFrameBeginInfo begin {XR_TYPE_FRAME_BEGIN_INFO};
		{
			Common::LockGuard queue_lock(XrQueueMutex());
			if (!Ok(xrBeginFrame(g.session, &begin), "xrBeginFrame")) {
				continue;
			}
		}
		XrCompositionLayerProjection     layer {XR_TYPE_COMPOSITION_LAYER_PROJECTION};
		XrCompositionLayerProjectionView views[2] {{XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW},
		                                           {XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW}};
		XrCompositionLayerQuad screen {XR_TYPE_COMPOSITION_LAYER_QUAD};
		const XrCompositionLayerBaseHeader* shown_layer = nullptr;
		XrFrameEndInfo end {XR_TYPE_FRAME_END_INFO};
		end.displayTime          = frame.predictedDisplayTime;
		end.environmentBlendMode = XR_ENVIRONMENT_BLEND_MODE_OPAQUE;
		const auto copy_start = std::chrono::steady_clock::now();
		const bool have_image = frame.shouldRender == XR_TRUE && UpdateSwapchain();
		timings[2].Add(copy_start);
		if (have_image) {
			if (g.shown_flat_screen) {
				// Let the compositor project a single plane for both eyes
				// at a comfortable, finite distance.
				screen.space = g.view_space;
				screen.eyeVisibility = XR_EYE_VISIBILITY_BOTH;
				screen.subImage = {g.swapchain, {{0, 0}, {
				    static_cast<int32_t>(g.shown_extent.width),
				    static_cast<int32_t>(g.shown_extent.height)}}, 0};
				screen.pose = {{0, 0, 0, 1}, {0, 0, -1.5f}};
				screen.size = {2.4f, 2.4f * g.shown_extent.height / g.shown_extent.width};
				shown_layer = reinterpret_cast<const XrCompositionLayerBaseHeader*>(&screen);
			} else {
				PlaceViews(frame.predictedDisplayTime, layer, views);
				shown_layer = reinterpret_cast<const XrCompositionLayerBaseHeader*>(&layer);
			}
			end.layerCount = 1;
			end.layers     = &shown_layer;
		}
		const auto submit_start = std::chrono::steady_clock::now();
		bool submitted_vr_gameplay = false;
		{
			Common::LockGuard queue_lock(XrQueueMutex());
			if (Ok(xrEndFrame(g.session, &end), "xrEndFrame") && end.layerCount) {
				++submissions;
				submitted_vr_gameplay = g.frame_generation_layer && !g.shown_flat_screen &&
				                        frame.shouldRender == XR_TRUE;
				if (last_submitted == g.shown_sequence) ++repeated_sources;
				else if (g.shown_pair) {
					++fresh_pairs;
					if (!g.shown_flat_screen && last_fresh_display_time > 0 &&
					    frame.predictedDisplayTime > last_fresh_display_time) {
						pair_intervals_ms.push_back((frame.predictedDisplayTime - last_fresh_display_time) / 1.0e6);
					}
					last_fresh_display_time = g.shown_flat_screen ? 0 : frame.predictedDisplayTime;
				} else last_fresh_display_time = 0;
				last_submitted = g.shown_sequence;
			}
		}
		if (submitted_vr_gameplay) {
			if (last_submit_display_time > 0 && frame.predictedDisplayTime > last_submit_display_time) {
				const uint64_t delta_ns = static_cast<uint64_t>(frame.predictedDisplayTime - last_submit_display_time);
				if (delta_ns >= 4'000'000ull && delta_ns <= 100'000'000ull) {
					submit_deltas_ns[submit_delta_count % submit_deltas_ns.size()] = delta_ns;
					++submit_delta_count;
				}
			}
			last_submit_display_time = frame.predictedDisplayTime;
			uint64_t median_ns = 0;
			uint32_t target_hz = 0;
			if (submit_delta_count > 0) {
				const size_t n = std::min(submit_delta_count, submit_deltas_ns.size());
				std::array<uint64_t, 8> sorted = submit_deltas_ns;
				std::sort(sorted.begin(), sorted.begin() + static_cast<std::ptrdiff_t>(n));
				median_ns = sorted[(n - 1) / 2];
				target_hz = static_cast<uint32_t>(
				    std::clamp<long long>(std::llround(1.0e9 / static_cast<double>(median_ns)), 10, 240));
			}
			std::lock_guard pacing_lock(g.pacing_mutex);
			++g.pacing_submit_count;
			g.pacing_last_submit_qpc = QueryQpcCounter();
			if (median_ns > 0 && target_hz > 0) {
				g.pacing_period_ns = median_ns;
				g.pacing_target_hz = target_hz;
				g.pacing_active = true;
			}
		} else {
			last_submit_display_time = 0;
			std::lock_guard pacing_lock(g.pacing_mutex);
			g.pacing_active = false;
		}
		timings[3].Add(submit_start);
		const auto now = std::chrono::steady_clock::now();
		const double seconds = std::chrono::duration<double>(now - report_time).count();
		if (seconds >= 10.0) {
#if defined(KYTY_VR_PROFILE_CAPTURE)
			// The hybrid host can exit without flushing the renderer DLL's LLVM counters.
			if (__llvm_profile_write_file() != 0) {
				Log::WriteToConsoleAndLog("VR training: failed to write the renderer profile\n");
			}
#endif
			Log::WriteToConsoleAndLog(fmt::format(
			    "OpenXR source: {:.1f} new stereo pairs/s, {:.1f} app submissions/s, {} repeated sources; "
			    "frame generation {} (generated display rate must be measured by the bridge)\n",
			    fresh_pairs / seconds, submissions / seconds, repeated_sources,
			    g.frame_generation_layer ? "delegated to OFXR" : "off"));
			const auto produced = g.produced_pairs.load(std::memory_order_relaxed);
			Log::WriteToConsoleAndLog(fmt::format("VR producer: {:.1f} same-frame pairs queued/s\n",
			    (produced - previous_produced) / seconds));
			previous_produced = produced;
			if (!pair_intervals_ms.empty()) {
				std::sort(pair_intervals_ms.begin(), pair_intervals_ms.end());
				const auto n = pair_intervals_ms.size();
				Log::WriteToConsoleAndLog(fmt::format(
				    "OpenXR fresh gameplay pair intervals ms: median {:.2f}, p95 {:.2f}, max {:.2f} ({} gaps)\n",
				    pair_intervals_ms[(n - 1) / 2], pair_intervals_ms[(95 * n - 1) / 100],
				    pair_intervals_ms.back(), n));
				pair_intervals_ms.clear();
			}
			if (submissions || g.frame_generation_layer) {
				Log::WriteToConsoleAndLog(fmt::format(
				    "OpenXR timing ms mean/max: runtime wait {:.2f}/{:.2f}, source readiness {:.2f}/{:.2f}, "
				    "image copy/release {:.2f}/{:.2f}, frame submission {:.2f}/{:.2f}, "
				    "prior copy pending at frame start {}\n",
				    timings[0].Mean(), timings[0].maximum, timings[1].Mean(), timings[1].maximum,
				    timings[2].Mean(), timings[2].maximum, timings[3].Mean(), timings[3].maximum,
				    copies_still_pending));
			}
			timings = {};
			fresh_pairs = repeated_sources = submissions = 0;
			copies_still_pending = 0;
			report_time = now;
		}
	}
}

} // namespace

void OpenXrInit() {
	if (!FlatCameraVrEnabled()) {
		return;
	}
	InstallVrCullingHooks();
	if (const char* env = std::getenv("KYTY_OPENXR");
	    env != nullptr && std::strcmp(env, "0") == 0) {
		return;
	}
	const char*          extensions[] = {XR_KHR_VULKAN_ENABLE_EXTENSION_NAME};
	XrInstanceCreateInfo info {XR_TYPE_INSTANCE_CREATE_INFO};
	std::strcpy(info.applicationInfo.applicationName, "KytyPS5");
	std::strcpy(info.applicationInfo.engineName, "Kyty");
	info.applicationInfo.apiVersion = XR_API_VERSION_1_0;
	info.enabledExtensionCount      = 1;
	info.enabledExtensionNames      = extensions;
	// An explicit, process-local layer keeps the experimental generator separate
	// from the normal VR launcher and from any older globally armed bridge.
	const char* generation_layer = "XR_APILAYER_OFXRBridge";
	if (const char* requested = std::getenv("KYTY_VR_FRAME_GENERATION");
	    requested != nullptr && std::strcmp(requested, "ofxr") == 0) {
		if (!SameFrameStereoEnabled()) {
			Log::WriteToConsoleAndLog("OpenXR: OFXR requires same-frame stereo; generation not enabled\n");
		} else {
			uint32_t count = 0;
			if (XR_SUCCEEDED(xrEnumerateApiLayerProperties(0, &count, nullptr))) {
				std::vector<XrApiLayerProperties> layers(count, {XR_TYPE_API_LAYER_PROPERTIES});
				if (XR_SUCCEEDED(xrEnumerateApiLayerProperties(count, &count, layers.data()))) {
					for (const auto& layer : layers) {
						if (std::strcmp(layer.layerName, generation_layer) != 0) continue;
						info.enabledApiLayerCount = 1;
						info.enabledApiLayerNames = &generation_layer;
						g.frame_generation_layer = true;
						Log::WriteToConsoleAndLog(fmt::format(
						    "OpenXR: OFXR layer {} enabled for same-frame stereo pairs\n", layer.layerVersion));
						break;
					}
				}
			}
			if (!g.frame_generation_layer)
				Log::WriteToConsoleAndLog("OpenXR: OFXR layer unavailable; normal stereo rendering retained\n");
		}
	}
	if (XR_FAILED(xrCreateInstance(&info, &g.instance))) {
		DestroyInstance("no runtime available");
		return;
	}
	XrSystemGetInfo system {XR_TYPE_SYSTEM_GET_INFO};
	system.formFactor = XR_FORM_FACTOR_HEAD_MOUNTED_DISPLAY;
	if (XR_FAILED(xrGetSystem(g.instance, &system, &g.system))) {
		DestroyInstance("no headset available");
		return;
	}
	PFN_xrGetVulkanGraphicsRequirementsKHR get_requirements = nullptr;
	PFN_xrGetVulkanInstanceExtensionsKHR   get_extensions[2] {};
	xrGetInstanceProcAddr(g.instance, "xrGetVulkanGraphicsRequirementsKHR",
	                      reinterpret_cast<PFN_xrVoidFunction*>(&get_requirements));
	xrGetInstanceProcAddr(g.instance, "xrGetVulkanInstanceExtensionsKHR",
	                      reinterpret_cast<PFN_xrVoidFunction*>(&get_extensions[0]));
	// Both queries share one signature.
	xrGetInstanceProcAddr(g.instance, "xrGetVulkanDeviceExtensionsKHR",
	                      reinterpret_cast<PFN_xrVoidFunction*>(&get_extensions[1]));
	xrGetInstanceProcAddr(g.instance, "xrGetVulkanGraphicsDeviceKHR",
	                      reinterpret_cast<PFN_xrVoidFunction*>(&g.get_graphics_device));
	XrGraphicsRequirementsVulkanKHR requirements {XR_TYPE_GRAPHICS_REQUIREMENTS_VULKAN_KHR};
	if (get_requirements == nullptr || get_extensions[0] == nullptr ||
	    get_extensions[1] == nullptr || g.get_graphics_device == nullptr ||
	    XR_FAILED(get_requirements(g.instance, g.system, &requirements))) {
		DestroyInstance("the runtime does not support XR_KHR_vulkan_enable");
		return;
	}
	for (int i = 0; i < 2; i++) {
		uint32_t size = 0;
		get_extensions[i](g.instance, g.system, 0, &size, nullptr);
		std::string names(size, '\0');
		get_extensions[i](g.instance, g.system, size, &size, names.data());
		g.extensions[i] = Common::Split(names.c_str(), ' ');
	}
	XrViewConfigurationView views[2] {{XR_TYPE_VIEW_CONFIGURATION_VIEW},
	                                  {XR_TYPE_VIEW_CONFIGURATION_VIEW}};
	uint32_t                count = 0;
	xrEnumerateViewConfigurationViews(g.instance, g.system,
	                                  XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO, 2, &count, views);
	g.eye = {views[0].recommendedImageRectWidth, views[0].recommendedImageRectHeight};
    if (FlatCameraVrEnabled() && g.eye.width > 2048) {
        const double scale = 2048.0 / g.eye.width;
        g.eye.height = std::max(16u, static_cast<uint32_t>(g.eye.height * scale) & ~15u);
        g.eye.width = 2048;
    }
	const bool headset_sizing = HeadsetProjectionEnabled() && count == 2 &&
	                            views[0].recommendedImageRectHeight > 0;
	double pixel_multiplier = 1.0;
	if (FlatCameraVrEnabled()) {
		const char* setting = std::getenv("KYTY_VR_OUTPUT_PIXELS");
		const float pixels = setting ? std::strtof(setting, nullptr) : 1.0f;
		const float maximum = headset_sizing ? 6.5f : 4.0f;
		pixel_multiplier = std::isfinite(pixels) ? std::clamp(pixels, 1.0f, maximum) : 1.0f;
		// Apply the preview's multiplier in the final eye aspect ratio. Scaling here
		// would let the temporary widescreen dimensions hit the runtime's cap early.
		const double scale = headset_sizing ? 1.0 : std::sqrt(pixel_multiplier);
		g.eye.width = std::min(views[0].maxImageRectWidth, static_cast<uint32_t>(g.eye.width * scale) & ~15u);
		g.eye.height = std::min(views[0].maxImageRectHeight, static_cast<uint32_t>(g.eye.height * scale) & ~15u);
	}
	// Keep the pixel budget but spend more of it on horizontal samples for Astro Bot's
	// widescreen source. The submitted FOV still comes from the actual camera.
	const char* hybrid = std::getenv("ASTROHYBRID_VR");
	if (hybrid && std::strcmp(hybrid, "1") == 0) {
		constexpr double aspect = 16.0 / 9.0;
		const double area = double(g.eye.width) * g.eye.height;
		const double height = std::min({std::sqrt(area / aspect),
		    double(views[0].maxImageRectHeight), views[0].maxImageRectWidth / aspect});
		const auto aligned_height = static_cast<uint32_t>(height) & ~15u;
		if (aligned_height >= 16) {
			g.eye.height = aligned_height;
			g.eye.width = static_cast<uint32_t>(aligned_height * aspect) & ~15u;
		}
	}
	if (headset_sizing) {
		const double aspect = std::clamp(double(views[0].recommendedImageRectWidth) /
		                                  views[0].recommendedImageRectHeight, 0.85, 1.18);
		const double area = double(g.eye.width) * g.eye.height * pixel_multiplier;
		const auto max_width = std::min(views[0].maxImageRectWidth, views[1].maxImageRectWidth);
		const auto max_height = std::min(views[0].maxImageRectHeight, views[1].maxImageRectHeight);
		const double height = std::min({std::sqrt(area / aspect), double(max_height),
		                               max_width / aspect});
		const auto width = static_cast<uint32_t>(height * aspect) & ~15u;
		const auto aligned_height = static_cast<uint32_t>(height) & ~15u;
		if (width >= 16 && aligned_height >= 16) g.eye = vk::Extent2D {width, aligned_height};
		// Absolute presets are independent of the runtime's recommended size.
		// Keep the headset aspect and projection, with the runtime's per-eye
		// limits enforced here and the GPU's packed-staging limit below.
		if (const char* setting = std::getenv("KYTY_VR_EYE_WIDTH"); setting && *setting) {
			char* end = nullptr;
			const auto requested = std::strtoul(setting, &end, 10);
			if (end != setting && *end == '\0' && requested >= 1024 && requested <= 8192) {
				const double height = std::min({requested / aspect, double(max_height), max_width / aspect});
				const auto width = static_cast<uint32_t>(height * aspect + 0.001) & ~15u;
				const auto aligned_height = static_cast<uint32_t>(height) & ~15u;
				if (width >= 16 && aligned_height >= 16) g.eye = vk::Extent2D {width, aligned_height};
			}
		}
	}
	XrSystemProperties properties {XR_TYPE_SYSTEM_PROPERTIES};
	xrGetSystemProperties(g.instance, g.system, &properties);
	Log::WriteToConsoleAndLog(fmt::format("OpenXR: headset '{}' ready\n", properties.systemName));
}

void OpenXrAppendExtensions(std::vector<const char*>&                   out,
                            const std::vector<vk::ExtensionProperties>& available, bool device) {
	if (g.instance == XR_NULL_HANDLE) {
		return;
	}
	for (const auto& name: g.extensions[device ? 1 : 0]) {
		const auto same = [&](const char* other) { return name == other; };
		if (std::any_of(available.begin(), available.end(),
		                [&](const auto& extension) { return same(extension.extensionName); }) &&
		    std::none_of(out.begin(), out.end(), same)) {
			out.push_back(name.c_str());
		}
	}
	if (g.frame_generation_layer) {
		// The interop requires Win32 shared semaphores. An upper OpenXR layer
		// can return only the base runtime's extension string; request the
		// bridge's known dependencies directly when the driver supports them.
		const std::vector<const char*> interop = device
		    ? std::vector<const char*>{"VK_KHR_external_memory", "VK_KHR_external_memory_win32",
		                                        "VK_KHR_external_semaphore", "VK_KHR_external_semaphore_win32"}
		    : std::vector<const char*>{"VK_KHR_external_memory_capabilities",
		                                        "VK_KHR_external_semaphore_capabilities"};
		for (const auto* required : interop) {
			if (std::any_of(available.begin(), available.end(), [&](const auto& extension) {
				    return std::strcmp(extension.extensionName, required) == 0;
				}) && std::none_of(out.begin(), out.end(), [&](const auto* enabled) {
				    return std::strcmp(enabled, required) == 0;
				})) out.push_back(required);
		}
		for (const auto* name : out) {
			if (std::strstr(name, "external_") != nullptr)
				Log::WriteToConsoleAndLog(fmt::format("OpenXR interop {} extension: {}\n",
				    device ? "device" : "instance", name));
		}
	}
}

bool OpenXrPhysicalDevice(vk::Instance instance, vk::PhysicalDevice& out) {
	VkPhysicalDevice device = VK_NULL_HANDLE;
	if (g.instance == XR_NULL_HANDLE ||
	    XR_FAILED(g.get_graphics_device(g.instance, g.system, static_cast<VkInstance>(instance),
	                                    &device))) {
		return false;
	}
	out = vk::PhysicalDevice(device);
	return true;
}

void OpenXrStartSession(GraphicContext& graphics) {
	if (g.instance == XR_NULL_HANDLE) {
		return;
	}
	// The runtime must be asked for its GPU before a session is created.
	vk::PhysicalDevice required;
	if (!OpenXrPhysicalDevice(graphics.instance, required) ||
	    required != graphics.physical_device) {
		DestroyInstance("the headset runs on another GPU; select it with --gpu-index");
		return;
	}
	g.graphics = &graphics;
	if (g.frame_generation_layer) {
		for (const auto* name : {"vkImportSemaphoreWin32HandleKHR", "vkCreateImage", "vkCmdCopyImageToBuffer"}) {
			const auto proc = VULKAN_HPP_DEFAULT_DISPATCHER.vkGetDeviceProcAddr(
			    static_cast<VkDevice>(graphics.device), name);
			Log::WriteToConsoleAndLog(fmt::format("OpenXR interop function {}: {}\n",
			    name, proc ? "available" : "unavailable"));
		}
	}
	// Staging packs both eyes into one Vulkan image, while OpenXR's limits
	// describe each array layer independently.
	const auto max_image = graphics.physical_device_properties.limits.maxImageDimension2D;
	if (HeadsetProjectionEnabled() &&
	    (g.eye.width > max_image / 2 || g.eye.height > max_image)) {
		const double scale = std::min(double(max_image / 2) / g.eye.width,
		                              double(max_image) / g.eye.height);
		g.eye.width = static_cast<uint32_t>(g.eye.width * scale) & ~15u;
		g.eye.height = static_cast<uint32_t>(g.eye.height * scale) & ~15u;
	}
#if defined(_WIN32)
    if (HeadsetProjectionEnabled()) {
        double ratio = 1.0;
        const bool dlss_on = Config::PlayroomDlssRequested();
        const auto dlss_mode = Config::GetPlayroomDlssMode();
        if (dlss_on) {
            switch (dlss_mode) {
                case Config::PlayroomDlssMode::Quality: ratio = 1.0 / 1.5; break;
                case Config::PlayroomDlssMode::Balanced: ratio = 1.0 / 1.724; break;
                case Config::PlayroomDlssMode::Performance: ratio = 0.50; break;
                case Config::PlayroomDlssMode::UltraPerformance: ratio = 1.0 / 3.0; break;
                case Config::PlayroomDlssMode::Dlaa: ratio = 1.0; break;
                default: break;
            }
        }
        bool has_scale_override = false;
        if (const char* scale_str = std::getenv("KYTY_VR_RENDER_SCALE"); scale_str && *scale_str) {
            const double parsed = std::strtod(scale_str, nullptr);
            if (std::isfinite(parsed) && parsed >= 0.30 && parsed <= 1.0) {
                ratio = parsed;
                has_scale_override = true;
            }
        }
        (void)has_scale_override;
        char vr_res_buf[32]{};
        std::snprintf(vr_res_buf, sizeof(vr_res_buf), "%ux%u", g.eye.width, g.eye.height);
        _putenv_s("APS5_VR_EYE_RESOLUTION", vr_res_buf);
        unsigned rw = 0, rh = 0;
        const bool applied = SetPlayroomEyeResolution(g.eye.width, g.eye.height, ratio, 0, 0, &rw, &rh);
        Log::WriteToConsoleAndLog(fmt::format("Playroom eye resolution: {} {}x{} (scene {}x{}, scale {:.3f})\n",
            applied ? "configured" : "unsupported executable for", g.eye.width, g.eye.height, rw, rh, ratio));
    }
#endif
    const char* side_option = std::getenv("KYTY_OPENXR_SIDE_QUEUE");
    g.dedicated_queue = FlatCameraVrEnabled() && graphics.xr_queue != nullptr &&
                        !(side_option && side_option[0] == '0');
    g.side_queue = g.dedicated_queue;
    const auto queue_index = g.dedicated_queue ? graphics.xr_queue_index : 0u;
    Log::WriteToConsoleAndLog(fmt::format("OpenXR: graphics queue {} ({})\n",
        queue_index, g.dedicated_queue ? "separate from game rendering and CPU readbacks" :
        (g.side_queue ? "separate from game rendering" : "shared with game rendering")));
	XrGraphicsBindingVulkanKHR binding {XR_TYPE_GRAPHICS_BINDING_VULKAN_KHR};
	binding.instance         = static_cast<VkInstance>(graphics.instance);
	binding.physicalDevice   = static_cast<VkPhysicalDevice>(graphics.physical_device);
	binding.device           = static_cast<VkDevice>(graphics.device);
	binding.queueFamilyIndex = graphics.queue_family;
	binding.queueIndex       = queue_index;
	XrSessionCreateInfo info {XR_TYPE_SESSION_CREATE_INFO};
	info.next     = &binding;
	info.systemId = g.system;
	XrReferenceSpaceCreateInfo space {XR_TYPE_REFERENCE_SPACE_CREATE_INFO};
	space.poseInReferenceSpace = {{0, 0, 0, 1}, {0, 0, 0}};
	const auto reference       = [&](XrReferenceSpaceType type, XrSpace& out) {
		space.referenceSpaceType = type;
		return Ok(xrCreateReferenceSpace(g.session, &space, &out), "xrCreateReferenceSpace");
	};
	if (!Ok(xrCreateSession(g.instance, &info, &g.session), "xrCreateSession") ||
	    !reference(XR_REFERENCE_SPACE_TYPE_VIEW, g.view_space) ||
	    !reference(XR_REFERENCE_SPACE_TYPE_LOCAL, g.local_space) || !CreateSwapchain()) {
		DestroyInstance("the headset session could not be created");
		return;
	}
	if (!CreateInput()) {
		g.action_set = XR_NULL_HANDLE;
	}
	vk::CommandPoolCreateInfo pool {};
	pool.queueFamilyIndex = graphics.queue_family;
	pool.flags            = vk::CommandPoolCreateFlagBits::eResetCommandBuffer;
	(void)graphics.device.createCommandPool(&pool, nullptr, &g.pool);
	vk::CommandBufferAllocateInfo allocate {};
	allocate.commandPool        = g.pool;
	allocate.level              = vk::CommandBufferLevel::ePrimary;
	allocate.commandBufferCount = 1;
	(void)graphics.device.allocateCommandBuffers(&allocate, &g.command);
	vk::FenceCreateInfo fence {};
	(void)graphics.device.createFence(&fence, nullptr, &g.fence);
	const auto* async_copy = std::getenv("ASTROHYBRID_VR_ASYNC_COPY");
	g.async_copy = !async_copy || std::strcmp(async_copy, "0") != 0;
	Log::WriteToConsoleAndLog(fmt::format("OpenXR: headset copy fence {}\n",
	    g.async_copy ? "deferred until staging reuse" : "waited before release"));

	g.running = true;
	g.thread  = std::thread(ThreadMain);
}

void OpenXrShutdown() {
	g.running = false;
	g.source_published.notify_one();
	if (g.thread.joinable()) {
		g.thread.join();
	}
	if (g.graphics == nullptr) {
		DestroyInstance(nullptr);
		return;
	}
	{
		Common::LockGuard queue_lock(XrQueueMutex());
		(void)g.graphics->device.waitIdle();
	}
	DestroyInstance(nullptr);
	g.copy_pending = false;
	g.held = -1;
	g.latest = -1;
	g.shown_sequence = 0;
	g.publication_sequence = 0;
	{
		std::lock_guard pacing_lock(g.pacing_mutex);
		g.pacing_active = false;
		g.pacing_submit_count = 0;
		g.pacing_last_submit_qpc = 0;
		g.pacing_period_ns = 0;
		g.pacing_target_hz = 0;
	}
	for (auto& slot: g.staging) {
		slot.sequence = 0;
		slot.producer = nullptr;
		if (slot.image.image != nullptr) {
			g.graphics->DeleteImage(slot.image);
		}
	}
	g.graphics->device.destroyFence(g.fence, nullptr);
	g.graphics->device.destroyCommandPool(g.pool, nullptr);
	g.graphics = nullptr;
}

void OpenXrSetFlatProjection(float sx, float sy, float ox, float oy) {
    if (!FlatCameraVrEnabled() || !std::isfinite(sx) || !std::isfinite(sy) ||
        !std::isfinite(ox) || !std::isfinite(oy) || sx <= 0 || sy <= 0 ||
        std::abs(ox) >= 1 || std::abs(oy) >= 1) return;
    // A projection usually repeats across camera uploads for the same eye.
    // Publish on every call since the other eye can change the shared FOV.
    struct Projection {
        std::array<float, 4> inputs{};
        XrFovf angles{};
    };
    static thread_local std::array<Projection, 2> projections{};
    auto& projection = projections[CameraRenderEye()];
    const std::array<float, 4> inputs{sx, sy, ox, oy};
    if (projection.inputs != inputs) {
        projection.angles = {std::atan((-1+ox)/sx), std::atan((1+ox)/sx),
                             std::atan((1+oy)/sy), std::atan((-1+oy)/sy)};
        projection.inputs = inputs;
    }
    std::lock_guard lock(g.input_mutex);
    g.flat_fov = projection.angles;
}

VrPose OpenXrGetEyePose(int eye) {
    if(eye<0 || eye>1 || !g.running) return {};
    std::lock_guard lock(g.input_mutex);
    return g.eye_poses[eye];
}

VrFramePose OpenXrGetFramePose() {
	if (!g.running) return {};
	VrFramePose pose;
	{
		std::lock_guard lock(g.input_mutex);
		if (g.head.valid) g.last_head_read = g.head;
		pose = {g.head, {g.eye_poses[0], g.eye_poses[1]}, g.eye_fovs, g.input_recenter_generation};
	}
	static const bool align_overlays = [] {
		const char* setting = std::getenv("ASTROHYBRID_VR_ALIGN_OVERLAYS");
		return HeadsetProjectionEnabled() && (!setting || std::strcmp(setting, "0") != 0);
	}();
	if (align_overlays) {
		const bool aligned = AlignScreenSpaceOverlays(pose, 2.5f);
		static bool reported = false;
		if (aligned && !reported) {
			Log::WriteToConsoleAndLog("OpenXR: screen-space overlays converge at 2.5 metres\n");
			reported = true;
		}
	}
	return pose;
}

VrPose OpenXrGetHeadPose() {
	if (!g.running) {
		return {};
	}
	std::lock_guard lock(g.input_mutex);
	if (g.head.valid) {
		g.last_head_read = g.head;
	}
	return g.head;
}

VrControllerInput OpenXrGetController(int hand) {
	if (!g.running) {
		return {};
	}
	std::lock_guard lock(g.input_mutex);
	return g.input[hand];
}

void OpenXrSetControllerHaptics(float left_amplitude, float right_amplitude) {
	g.haptic_target[0].store(std::clamp(left_amplitude, 0.0f, 1.0f), std::memory_order_relaxed);
	g.haptic_target[1].store(std::clamp(right_amplitude, 0.0f, 1.0f), std::memory_order_relaxed);
}

void OpenXrQueueEyeSource(CommandBuffer& command, const VulkanImage& source) {
	if (!g.running) {
		return;
	}
	std::lock_guard lock(g.mutex);
	const int index = SelectWriteSlot(g.staging, g.latest, g.held);
	auto&      slot       = g.staging[index];
	slot.paired = false;
	slot.flat_screen = false;
	slot.content_extent = g.eye;
	const auto vk_command = command.Handle();
	Barrier(vk_command, slot.image.image, vk::ImageLayout::eUndefined,
	        vk::ImageLayout::eTransferDstOptimal, 1, TRANSFER, TRANSFER_WRITE);
	vk::ImageBlit blit {};
	blit.srcSubresource = {vk::ImageAspectFlagBits::eColor, 0, 0, 1};
	blit.srcOffsets[1]  = vk::Offset3D {static_cast<int32_t>(source.extent.width),
	                                    static_cast<int32_t>(source.extent.height), 1};
	blit.dstSubresource = {vk::ImageAspectFlagBits::eColor, 0, 0, 1};
	blit.dstOffsets[1]  = vk::Offset3D {static_cast<int32_t>(slot.image.extent.width),
	                                    static_cast<int32_t>(slot.image.extent.height), 1};
    if(FlatStereoEnabled()) {
        const int eye=CameraRenderEye();
        const int32_t half=static_cast<int32_t>(slot.image.extent.width/2);
        if(g.latest>=0) {
            const auto& prior=g.staging[g.latest];
            vk::ImageCopy previous{};
            previous.srcSubresource={vk::ImageAspectFlagBits::eColor,0,0,1};
            previous.dstSubresource={vk::ImageAspectFlagBits::eColor,0,0,1};
            previous.extent=slot.image.extent;
            vk_command.copyImage(prior.image.image,vk::ImageLayout::eTransferSrcOptimal,
                                 slot.image.image,vk::ImageLayout::eTransferDstOptimal,1,&previous);
            for(int i=0;i<2;++i){slot.eye_heads[i]=prior.eye_heads[i];slot.eye_fovs[i]=prior.eye_fovs[i];}
            Barrier(vk_command,slot.image.image,vk::ImageLayout::eTransferDstOptimal,
                    vk::ImageLayout::eTransferDstOptimal,1,TRANSFER_WRITE,TRANSFER_WRITE);
        } else {
            const vk::ClearColorValue black{std::array<float,4>{0,0,0,1}};
            const vk::ImageSubresourceRange range{vk::ImageAspectFlagBits::eColor,0,1,0,1};
            vk_command.clearColorImage(slot.image.image,vk::ImageLayout::eTransferDstOptimal,black,range);
            Barrier(vk_command,slot.image.image,vk::ImageLayout::eTransferDstOptimal,
                    vk::ImageLayout::eTransferDstOptimal,1,TRANSFER_WRITE,TRANSFER_WRITE);
        }
        blit.dstOffsets[0].x=eye*half;
        blit.dstOffsets[1].x=(eye+1)*half;
        vk_command.blitImage(source.image,vk::ImageLayout::eTransferSrcOptimal,slot.image.image,
                             vk::ImageLayout::eTransferDstOptimal,1,&blit,vk::Filter::eLinear);
    } else if (FlatCameraVrEnabled()) {
        std::array<vk::ImageBlit,2> views{blit,blit};
        const int32_t half=static_cast<int32_t>(slot.image.extent.width/2);
        views[0].dstOffsets[1].x=half;
        views[1].dstOffsets[0].x=half;
        vk_command.blitImage(source.image,vk::ImageLayout::eTransferSrcOptimal,slot.image.image,
                             vk::ImageLayout::eTransferDstOptimal,2,views.data(),vk::Filter::eLinear);
    } else {
	vk_command.blitImage(source.image, vk::ImageLayout::eTransferSrcOptimal, slot.image.image,
	                     vk::ImageLayout::eTransferDstOptimal, 1, &blit, vk::Filter::eLinear);
    }
	Barrier(vk_command, slot.image.image, vk::ImageLayout::eTransferDstOptimal,
	        vk::ImageLayout::eTransferSrcOptimal, 1, TRANSFER_WRITE, TRANSFER_READ);
	auto& scheduler = command.GetContext().GetCommandScheduler();
	slot.tick       = scheduler.CurrentTick();
	slot.producer = &scheduler.GetMasterSemaphore();
	slot.sequence = ++g.publication_sequence;
	g.latest        = index;
	g.source_published.notify_one();
	std::lock_guard input_lock(g.input_mutex);
	slot.head = g.last_head_read;
    slot.flat_fov = g.flat_fov;
    if(FlatStereoEnabled()) {
        const int eye=CameraRenderEye();
        slot.eye_heads[eye]=g.last_head_read;
        slot.eye_fovs[eye]=g.flat_fov;
        static uint64_t stereo_frames=0;
        ++stereo_frames;
        if(stereo_frames<=2 || stereo_frames%600==0) {
            const auto& left=g.eye_poses[0];const auto& right=g.eye_poses[1];
            const float dx=right.position[0]-left.position[0];
            const float dy=right.position[1]-left.position[1];
            const float dz=right.position[2]-left.position[2];
            std::printf("VR sequential stereo: frame %llu eye %d, runtime eyes %d/%d, separation %.1f mm\n",
                static_cast<unsigned long long>(stereo_frames),eye,left.valid,right.valid,
                1000.0f*std::sqrt(dx*dx+dy*dy+dz*dz));
        }
    }
}

bool OpenXrQueueStereoPair(CommandBuffer& command, const VulkanImage& left,
                           const VulkanImage& right, const StereoFrameMetadata& frame) {
	if (!g.running || !FlatStereoEnabled() || command.IsInvalid() ||
	    !left.image || !right.image || left.image == right.image ||
	    left.extent.width == 0 || left.extent.height == 0 || left.extent != right.extent)
		return false;
	if (!frame.flat_screen && (!ValidStereoPose(frame.pose.head) ||
	    !ValidStereoPose(frame.pose.eyes[0]) || !ValidStereoPose(frame.pose.eyes[1]))) return false;
	for (const auto& fov: frame.fovs) {
		for (float angle: fov)
			if (!std::isfinite(angle)) return false;
		if (!(fov[0] < fov[1] && fov[3] < fov[2])) return false;
	}
	std::lock_guard lock(g.mutex);
	const int index = SelectWriteSlot(g.staging, g.latest, g.held);
	auto& slot = g.staging[index];
	const auto vk_command = command.Handle();
	Barrier(vk_command, slot.image.image, vk::ImageLayout::eUndefined,
	        vk::ImageLayout::eTransferDstOptimal, 1, TRANSFER, TRANSFER_WRITE);
	const int32_t half = static_cast<int32_t>(slot.image.extent.width / 2);
	const double scale = std::min({1.0, double(g.eye.width) / left.extent.width,
	                               double(g.eye.height) / left.extent.height});
	slot.content_extent = vk::Extent2D {
	    std::max(1u, static_cast<uint32_t>(std::round(left.extent.width * scale))),
	    std::max(1u, static_cast<uint32_t>(std::round(left.extent.height * scale)))};
	// The headset projection was applied to the entire source viewport. Map that
	// viewport to the entire eye image, including when their aspect ratios differ.
	if (frame.headset_projection) slot.content_extent = g.eye;
	static vk::Extent3D last_source {};
	static vk::Extent2D last_content {};
	static const char* last_mode = nullptr;
	const char* mode = frame.flat_screen ? "flat screen" :
	    frame.headset_projection ? "headset projection" : "game projection";
	if (last_source != left.extent || last_content != slot.content_extent ||
	    last_mode != mode) {
		last_source = left.extent;
		last_content = slot.content_extent;
		last_mode = mode;
		static std::atomic<uint32_t> mode_logs {0};
		if (mode_logs.fetch_add(1, std::memory_order_relaxed) < 80) {
			Log::WriteToConsoleAndLog(fmt::format(
			    "OpenXR: frame {} {} source {}x{} -> submitted {}x{} within {}x{} swapchain\n",
			    frame.id, mode,
			    left.extent.width, left.extent.height, slot.content_extent.width,
			    slot.content_extent.height, g.eye.width, g.eye.height));
		}
	}
	const VulkanImage* images[2] = {&left, &right};
	const int layer_count = frame.flat_screen ? 1 : 2;
	for (int eye = 0; eye < layer_count; ++eye) {
		vk::ImageBlit blit {};
		blit.srcSubresource = {vk::ImageAspectFlagBits::eColor, 0, 0, 1};
		blit.dstSubresource = {vk::ImageAspectFlagBits::eColor, 0, 0, 1};
		blit.srcOffsets[1] = {static_cast<int32_t>(images[eye]->extent.width),
		                       static_cast<int32_t>(images[eye]->extent.height), 1};
		blit.dstOffsets[0] = {eye * half, 0, 0};
		blit.dstOffsets[1] = {eye * half + static_cast<int32_t>(slot.content_extent.width),
		                       static_cast<int32_t>(slot.content_extent.height), 1};
		if (slot.content_extent.width == left.extent.width &&
		    slot.content_extent.height == left.extent.height &&
		    images[eye]->format == slot.image.format) {
			vk::ImageCopy copy {};
			copy.srcSubresource = blit.srcSubresource;
			copy.dstSubresource = blit.dstSubresource;
			copy.dstOffset = blit.dstOffsets[0];
			copy.extent = vk::Extent3D {slot.content_extent.width, slot.content_extent.height, 1};
			vk_command.copyImage(images[eye]->image, vk::ImageLayout::eTransferSrcOptimal,
			                     slot.image.image, vk::ImageLayout::eTransferDstOptimal, 1, &copy);
		} else {
			vk_command.blitImage(images[eye]->image, vk::ImageLayout::eTransferSrcOptimal,
			                     slot.image.image, vk::ImageLayout::eTransferDstOptimal,
			                     1, &blit, vk::Filter::eLinear);
		}
		slot.eye_heads[eye] = frame.pose.head;
		slot.rendered_eyes[eye] = frame.pose.eyes[eye];
		const auto& fov = frame.fovs[eye];
		slot.eye_fovs[eye] = {fov[0], fov[1], fov[2], fov[3]};
	}
	Barrier(vk_command, slot.image.image, vk::ImageLayout::eTransferDstOptimal,
	        vk::ImageLayout::eTransferSrcOptimal, 1, TRANSFER_WRITE, TRANSFER_READ);
	auto& scheduler = command.GetContext().GetCommandScheduler();
	slot.tick = scheduler.CurrentTick();
	slot.head = frame.pose.head;
	slot.flat_fov = slot.eye_fovs[0];
	slot.paired = true;
	slot.flat_screen = frame.flat_screen;
	slot.producer = &scheduler.GetMasterSemaphore();
	slot.sequence = ++g.publication_sequence;
	g.produced_pairs.fetch_add(1, std::memory_order_relaxed);
	// Both copies and their pose/FOV metadata become visible together.
	g.latest = index;
	g.source_published.notify_one();
	return true;
}

OpenXrPacingInfo OpenXrGetOfxrPacing() {
	if (!g.running || !g.frame_generation_layer) {
		return {};
	}
	std::lock_guard pacing_lock(g.pacing_mutex);
	if (!g.pacing_active || g.pacing_period_ns == 0 || g.pacing_target_hz == 0) {
		return {};
	}
	const auto freq = QueryQpcFreq();
	const auto now  = QueryQpcCounter();
	if (freq == 0 || now < g.pacing_last_submit_qpc || (now - g.pacing_last_submit_qpc) > freq / 4) {
		return {};
	}
	return OpenXrPacingInfo {
	    .active          = true,
	    .target_hz       = g.pacing_target_hz,
	    .period_ns       = g.pacing_period_ns,
	    .last_submit_qpc = g.pacing_last_submit_qpc,
	    .submit_count    = g.pacing_submit_count,
	};
}

} // namespace Libs::Vr
