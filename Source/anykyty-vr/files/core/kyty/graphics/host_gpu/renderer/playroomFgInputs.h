#ifndef EMULATOR_SRC_GRAPHICS_HOST_GPU_RENDERER_PLAYROOMFGINPUTS_H_
#define EMULATOR_SRC_GRAPHICS_HOST_GPU_RENDERER_PLAYROOMFGINPUTS_H_

#include "graphics/host_gpu/graphicContext.h"
#include "graphics/host_gpu/renderer/image/image.h"

#include <array>

namespace Libs::Graphics {

struct PlayroomFgMetadata {
	std::array<float, 16> view {};
	std::array<float, 16> projection {};
	vk::Extent2D render_extent {};
	uint64_t draw_flip = 0;
	float jitter_x = 0.0f;
	float jitter_y = 0.0f;
};

struct PlayroomFgSource {
	TableImageRef image;
	vk::Image backing;
	uint64_t address = 0;
	uint64_t writes = 0;
};

struct PlayroomFgCandidate {
	PlayroomFgSource motion;
	PlayroomFgSource depth;
	PlayroomFgMetadata metadata;
};

struct PlayroomFgImage {
	VulkanImage image;
	vk::ImageView view = nullptr;

	[[nodiscard]] bool Prepare(GraphicContext& graphics, const Image& source,
	                           vk::ImageAspectFlagBits aspect);
	void Copy(CommandRecorder command, Image& source, vk::ImageAspectFlagBits aspect);
	void Destroy(GraphicContext& graphics);
};

struct PlayroomFgSwapchainInfo {
	vk::Extent2D extent {};
	vk::Format format = vk::Format::eUndefined;
	uint32_t image_count = 0;
	bool focused = false;
};

struct PlayroomFgLease {
	vk::Semaphore semaphore = nullptr;
	uint64_t value = 0;
};

struct PlayroomFgFrame {
	PlayroomFgImage motion;
	PlayroomFgImage depth;
	PlayroomFgMetadata metadata;
	PlayroomFgLease sdk_lease;
	uint64_t producer_tick = 0;
	bool valid = false;
	bool sdk_attempted = false;
};

}

#endif
