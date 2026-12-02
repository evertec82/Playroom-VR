#pragma once

#include <vulkan/vulkan_core.h>

namespace Libs::Graphics {
struct PlayroomFgFrame;
struct PlayroomFgSwapchainInfo;
struct PlayroomFgLease;
}

namespace KytyShim::StreamlineRuntime {

PFN_vkGetInstanceProcAddr Initialize();
const char* LoaderPath(PFN_vkGetInstanceProcAddr* expected);
void ReportAdapter(VkPhysicalDevice device);
[[nodiscard]] bool WantsFrameGeneration() noexcept;
[[nodiscard]] bool BeforePresent(const Libs::Graphics::PlayroomFgFrame& frame,
                                 const Libs::Graphics::PlayroomFgSwapchainInfo& swapchain) noexcept;
[[nodiscard]] Libs::Graphics::PlayroomFgLease AfterPresent(bool presented) noexcept;
void ResetFrameGeneration() noexcept;
void Shutdown();

}
