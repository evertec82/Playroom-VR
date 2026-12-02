#if defined(ANYPS5_STREAMLINE_PROBE)

#include "prx/libSceAgcDriver/KytyShim/src/StreamlineRuntime.hpp"
#include "graphics/host_gpu/renderer/playroomFgInputs.h"
#include "graphics/host_gpu/vulkanCommon.h"
#include "loader/systemContent.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cassert>
#include <cinttypes>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <optional>
#include <string>
#include <string_view>
#include <type_traits>
#include <vector>

#include <windows.h>
#include <softpub.h>
#include <wincrypt.h>
#include <wintrust.h>

#include <sl.h>
#include <sl_dlss_g.h>
#include <sl_pcl.h>
#include <sl_reflex.h>

namespace KytyShim::StreamlineRuntime {
namespace {

static_assert(SL_VERSION_MAJOR == 2 && SL_VERSION_MINOR == 14 && SL_VERSION_PATCH == 1,
              "Frame generation requires Streamline SDK 2.14.1");

struct Runtime {
    PFN_vkGetInstanceProcAddr loader = nullptr;
    HMODULE interposer = nullptr;
    PFun_slShutdown* shutdown = nullptr;
    PFun_slIsFeatureSupported* supported = nullptr;
    PFun_slIsFeatureLoaded* loaded = nullptr;
    std::string loaderPath;
    std::wstring pluginPath;
};

Runtime runtime;

using Libs::Graphics::PlayroomFgFrame;
using Libs::Graphics::PlayroomFgImage;
using Libs::Graphics::PlayroomFgLease;
using Libs::Graphics::PlayroomFgMetadata;
using Libs::Graphics::PlayroomFgSwapchainInfo;
using Matrix = std::array<std::array<double, 4>, 4>;

struct CameraHistory {
    Matrix worldToClip;
    sl::float3 position;
    sl::float3 forward;
    float fov;
    uint64_t flip = 0;
};

struct FrameFormat {
    vk::Extent2D output;
    vk::Extent2D render;
    vk::Format color;
    uint32_t imageCount;

    bool operator==(const FrameFormat&) const = default;
};

struct Generation {
    PFun_slGetNewFrameToken* tokenFor = nullptr;
    PFun_slSetConstants* setConstants = nullptr;
    PFun_slSetTagForFrame* setTags = nullptr;
    PFun_slDLSSGSetOptions* setOptions = nullptr;
    PFun_slDLSSGGetState* getState = nullptr;
    PFun_slReflexSetOptions* setReflex = nullptr;
    PFun_slReflexSleep* reflexSleep = nullptr;
    PFun_slPCLSetMarker* marker = nullptr;
    std::atomic_bool adapterReady = false;
    std::atomic_bool failed = false;
    std::optional<FrameFormat> format;
    std::optional<CameraHistory> camera;
    sl::FrameToken* token = nullptr;
    uint32_t frameIndex = 0;
    unsigned bindAttempts = 0;
    unsigned errorsLogged = 0;
    unsigned transitionsLogged = 0;
    unsigned statusErrorsLogged = 0;
    uint64_t taggedFrames = 0;
    uint32_t successfulPresents = 0;
    uint64_t activePresents = 0;
    uint64_t displayedFrames = 0;
    unsigned periodicReports = 0;
    bool ready = false;
    uint32_t active = 0;
    std::optional<uint32_t> supportedFrames;
} generation;

const sl::ViewportHandle viewport {0};

bool Enabled(const char* name) {
    const auto* value = std::getenv(name);
    return value != nullptr && std::strcmp(value, "1") == 0;
}

uint32_t RequestedGeneration() {
    static const uint32_t requested = [] {
        const auto* setting = std::getenv("PLAYROOM_FRAME_GENERATION");
        if (!setting || std::string_view(setting) == "off") return 0u;
        const std::string_view value(setting);
        if (value.size() == 2 && value[0] >= '2' && value[0] <= '6' && value[1] == 'x') {
            return static_cast<uint32_t>(value[0] - '1');
        }
        std::fprintf(stderr, "[playroom-fg] unknown request %s; keeping frame generation off\n", setting);
        return 0u;
    }();
    return requested;
}

bool TagDryRun() {
    static const bool requested = Enabled("PLAYROOM_FRAME_GENERATION_DRY_RUN");
    return requested;
}

void ReportFailure(const char* operation, sl::Result result) {
    if (generation.errorsLogged < 8) {
        ++generation.errorsLogged;
        std::fprintf(stderr, "[playroom-fg] %s returned %d\n", operation, static_cast<int>(result));
    }
}

Matrix RowVectorMatrix(const std::array<float, 16>& columns) {
    Matrix rows {};
    for (size_t i = 0; i < rows.size(); ++i) {
        std::copy_n(columns.begin() + i * 4, 4, rows[i].begin());
    }
    return rows;
}

Matrix Product(const Matrix& a, const Matrix& b) {
    Matrix value {};
    for (size_t row = 0; row < 4; ++row) {
        for (size_t column = 0; column < 4; ++column) {
            for (size_t k = 0; k < 4; ++k) value[row][column] += a[row][k] * b[k][column];
        }
    }
    return value;
}

constexpr Matrix identity {{
    {1, 0, 0, 0}, {0, 1, 0, 0}, {0, 0, 1, 0}, {0, 0, 0, 1},
}};

std::optional<Matrix> Inverse(Matrix value) {
    Matrix inverse = identity;
    for (size_t column = 0; column < 4; ++column) {
        size_t pivot = column;
        for (size_t row = column + 1; row < 4; ++row) {
            if (std::abs(value[row][column]) > std::abs(value[pivot][column])) pivot = row;
        }
        const double scale = value[pivot][column];
        if (!std::isfinite(scale) || std::abs(scale) < 1e-12) return std::nullopt;
        std::swap(value[column], value[pivot]);
        std::swap(inverse[column], inverse[pivot]);
        for (size_t k = 0; k < 4; ++k) {
            value[column][k] /= scale;
            inverse[column][k] /= scale;
        }
        for (size_t row = 0; row < 4; ++row) {
            if (row == column) continue;
            const double factor = value[row][column];
            for (size_t k = 0; k < 4; ++k) {
                value[row][k] -= factor * value[column][k];
                inverse[row][k] -= factor * inverse[column][k];
            }
        }
    }
    return inverse;
}

bool SetMatrix(sl::float4x4& result, const Matrix& value) {
    for (size_t row = 0; row < 4; ++row) {
        const auto& v = value[row];
        if (!std::ranges::all_of(v, [](double x) {
                return std::isfinite(x) && std::abs(x) < sl::INVALID_FLOAT;
            })) return false;
        result[static_cast<uint32_t>(row)] =
            sl::float4(static_cast<float>(v[0]), static_cast<float>(v[1]),
                       static_cast<float>(v[2]), static_cast<float>(v[3]));
    }
    return true;
}

float Dot(const sl::float3& a, const sl::float3& b) {
    return a.x * b.x + a.y * b.y + a.z * b.z;
}

std::optional<CameraHistory> SetCameraConstants(const PlayroomFgMetadata& frame,
                                               const std::optional<CameraHistory>& previous,
                                               sl::Constants& constants) {
    const auto& v = frame.view;
    auto p = frame.projection;
    const auto finite = [](float x) { return std::isfinite(x); };
    if (!std::ranges::all_of(v, finite) || !std::ranges::all_of(p, finite) ||
        v[3] != 0 || v[7] != 0 || v[11] != 0 || v[15] != 1 ||
        p[0] <= 0 || p[5] <= 0 || p[10] >= -1 || p[11] != -1 || p[14] >= 0 || p[15] != 0) {
        return std::nullopt;
    }

    const float jitterX = p[8] * frame.render_extent.width * 0.5f;
    const float jitterY = -p[9] * frame.render_extent.height * 0.5f;
    if (!finite(frame.jitter_x) || !finite(frame.jitter_y) ||
        std::abs(jitterX) > 1.5f || std::abs(jitterY) > 1.5f ||
        std::abs(jitterX + frame.jitter_x) > 0.01f || std::abs(jitterY + frame.jitter_y) > 0.01f) {
        return std::nullopt;
    }
    p[8] = p[9] = 0.0f;
    const auto projection = RowVectorMatrix(p);
    const auto worldToView = RowVectorMatrix(v);
    CameraHistory current {Product(worldToView, projection), {}, {}, 0.0f, frame.draw_flip};
    const auto inverseProjection = Inverse(projection);
    const auto clipToWorld = Inverse(current.worldToClip);
    if (!inverseProjection || !clipToWorld ||
        !SetMatrix(constants.cameraViewToClip, projection) ||
        !SetMatrix(constants.clipToCameraView, *inverseProjection)) {
        return std::nullopt;
    }

    const sl::float3 right {v[0], v[4], v[8]}, up {v[1], v[5], v[9]}, back {v[2], v[6], v[10]};
    const auto unit = [](const sl::float3& axis) { return std::abs(Dot(axis, axis) - 1.0f) < 0.05f; };
    if (!unit(right) || !unit(up) || !unit(back) ||
        std::abs(Dot(right, up)) >= 0.05f || std::abs(Dot(right, back)) >= 0.05f ||
        std::abs(Dot(up, back)) >= 0.05f) {
        return std::nullopt;
    }
    current.position = {
        -(right.x * v[12] + up.x * v[13] + back.x * v[14]),
        -(right.y * v[12] + up.y * v[13] + back.y * v[14]),
        -(right.z * v[12] + up.z * v[13] + back.z * v[14]),
    };
    current.forward = {-back.x, -back.y, -back.z};
    current.fov = 2.0f * std::atan(1.0f / p[5]);
    constants.cameraNear = p[14] / (p[10] - 1.0f);
    constants.cameraFar = p[14] / (p[10] + 1.0f);
    constants.cameraFOV = current.fov;
    constants.cameraAspectRatio = p[5] / p[0];
    if (!finite(current.position.x) || !finite(current.position.y) || !finite(current.position.z) ||
        !finite(constants.cameraNear) || !finite(constants.cameraFar) ||
        !finite(constants.cameraAspectRatio) || constants.cameraAspectRatio <= 0.0f ||
        constants.cameraNear <= 0.0f ||
        constants.cameraFar <= constants.cameraNear) {
        return std::nullopt;
    }

    bool contiguous = previous && current.flip > previous->flip && current.flip - previous->flip == 1;
    if (contiguous) {
        const sl::float3 delta {current.position.x - previous->position.x,
                                current.position.y - previous->position.y,
                                current.position.z - previous->position.z};
        const float cutDistance = std::max(1.0f, constants.cameraNear * 100.0f);
        contiguous = Dot(delta, delta) <= cutDistance * cutDistance &&
                     Dot(current.forward, previous->forward) >= 0.5f &&
                     std::abs(current.fov - previous->fov) <= current.fov * 0.2f;
    }
    const auto clipToPrev = contiguous ? Product(*clipToWorld, previous->worldToClip) : identity;
    const auto prevToClip = Inverse(clipToPrev);
    if (!prevToClip || !SetMatrix(constants.clipToPrevClip, clipToPrev) ||
        !SetMatrix(constants.prevClipToClip, *prevToClip)) {
        return std::nullopt;
    }
    SetMatrix(constants.clipToLensClip, identity);
    constants.jitterOffset = {jitterX, jitterY};
    constants.mvecScale = {-1.0f, -1.0f}; // Playroom TAA uses current minus previous in UV units.
    constants.cameraPinholeOffset = {0.0f, 0.0f};
    constants.cameraPos = current.position;
    constants.cameraRight = right;
    constants.cameraUp = up;
    constants.cameraFwd = current.forward;
    constants.depthInverted = sl::Boolean::eFalse;
    constants.cameraMotionIncluded = sl::Boolean::eTrue;
    constants.motionVectors3D = sl::Boolean::eFalse;
    constants.reset = contiguous ? sl::Boolean::eFalse : sl::Boolean::eTrue;
    return current;
}

void Report(const char* message) {
    std::fprintf(stderr, "[playroom-fg] %s\n", message);
}

bool VerifyNvidiaSignature(const std::filesystem::path& path) {
    WINTRUST_FILE_INFO file{};
    file.cbStruct = sizeof(file);
    file.pcwszFilePath = path.c_str();
    WINTRUST_DATA data{};
    data.cbStruct = sizeof(data);
    data.dwUIChoice = WTD_UI_NONE;
    data.fdwRevocationChecks = WTD_REVOKE_NONE;
    data.dwUnionChoice = WTD_CHOICE_FILE;
    data.pFile = &file;
    data.dwStateAction = WTD_STATEACTION_VERIFY;
    data.dwProvFlags = WTD_CACHE_ONLY_URL_RETRIEVAL;
    GUID action = WINTRUST_ACTION_GENERIC_VERIFY_V2;
    const auto result = WinVerifyTrust(nullptr, &action, &data);
    bool trusted = false;
    if (result == ERROR_SUCCESS) {
        auto* provider = WTHelperProvDataFromStateData(data.hWVTStateData);
        auto* signer = provider ? WTHelperGetProvSignerFromChain(provider, 0, FALSE, 0) : nullptr;
        auto* certificate = signer ? WTHelperGetProvCertFromChain(signer, 0) : nullptr;
        wchar_t name[128]{};
        trusted = certificate && certificate->pCert &&
                  CertGetNameStringW(certificate->pCert, CERT_NAME_SIMPLE_DISPLAY_TYPE, 0,
                                     nullptr, name, static_cast<DWORD>(std::size(name))) > 1 &&
                  std::wstring_view(name) == L"NVIDIA Corporation";
    }
    data.dwStateAction = WTD_STATEACTION_CLOSE;
    WinVerifyTrust(nullptr, &action, &data);
    return trusted;
}

template <typename Function>
Function* Export(HMODULE module, const char* name) {
    return reinterpret_cast<Function*>(reinterpret_cast<void*>(GetProcAddress(module, name)));
}

bool BindFrameGeneration() {
    if (generation.ready) return true;
    const auto getFunction = Export<PFun_slGetFeatureFunction>(runtime.interposer, "slGetFeatureFunction");
    generation.tokenFor = Export<PFun_slGetNewFrameToken>(runtime.interposer, "slGetNewFrameToken");
    generation.setConstants = Export<PFun_slSetConstants>(runtime.interposer, "slSetConstants");
    generation.setTags = Export<PFun_slSetTagForFrame>(runtime.interposer, "slSetTagForFrame");
    if (!getFunction || !generation.tokenFor || !generation.setConstants || !generation.setTags) {
        Report("missing frame generation exports; keeping interpolation off");
        generation.failed.store(true, std::memory_order_relaxed);
        return false;
    }
    const auto bind = [&](sl::Feature feature, const char* name, auto*& entry) {
        void* pointer = nullptr;
        const auto result = getFunction(feature, name, pointer);
        if (result != sl::Result::eOk || !pointer) {
            ReportFailure(name, result);
            return false;
        }
        entry = reinterpret_cast<std::remove_reference_t<decltype(entry)>>(pointer);
        return true;
    };
    if (!bind(sl::kFeatureDLSS_G, "slDLSSGSetOptions", generation.setOptions) ||
        !bind(sl::kFeatureDLSS_G, "slDLSSGGetState", generation.getState) ||
        !bind(sl::kFeatureReflex, "slReflexSetOptions", generation.setReflex) ||
        !bind(sl::kFeatureReflex, "slReflexSleep", generation.reflexSleep) ||
        !bind(sl::kFeaturePCL, "slPCLSetMarker", generation.marker)) {
        if (++generation.bindAttempts >= 8) {
            generation.failed.store(true, std::memory_order_relaxed);
        }
        return false;
    }
    if (!TagDryRun()) {
        sl::ReflexOptions reflex {};
        reflex.mode = sl::ReflexMode::eLowLatency;
        if (const auto result = generation.setReflex(reflex); result != sl::Result::eOk) {
            ReportFailure("slReflexSetOptions", result);
            generation.failed.store(true, std::memory_order_relaxed);
            return false;
        }
    }
    generation.ready = true;
    std::fprintf(stderr, "[playroom-fg] presentation API ready, mode=%s\n",
                 TagDryRun() ? "validation without generation" : "presentation");
    return true;
}

sl::DLSSGOptions Options(const FrameFormat& format, uint32_t generated) {
    sl::DLSSGOptions options {};
    options.mode = generated ? sl::DLSSGMode::eOn : sl::DLSSGMode::eOff;
    options.flags = sl::DLSSGFlags::eRetainResourcesWhenOff;
    options.numFramesToGenerate = std::max(1u, generated);
    options.numBackBuffers = format.imageCount;
    options.mvecDepthWidth = format.render.width;
    options.mvecDepthHeight = format.render.height;
    options.colorWidth = format.output.width;
    options.colorHeight = format.output.height;
    options.mvecBufferFormat = VK_FORMAT_R16G16_SFLOAT;
    options.depthBufferFormat = VK_FORMAT_D32_SFLOAT_S8_UINT;
    options.colorBufferFormat = static_cast<uint32_t>(format.color);
    options.queueParallelismMode = sl::DLSSGQueueParallelismMode::eBlockPresentingClientQueue;
    return options;
}

bool ApplyMode(const FrameFormat& format, uint32_t generated) {
    if (generation.format == format && generation.active == generated) return true;
    if (generated) {
        sl::DLSSGState discarded {};
        const auto result = generation.getState(viewport, discarded, nullptr);
        if (result != sl::Result::eOk) {
            ReportFailure("slDLSSGGetState(before enabling)", result);
            return false;
        }
    }
    const auto options = Options(format, generated);
    if (const auto result = generation.setOptions(viewport, options); result != sl::Result::eOk) {
        ReportFailure(generated ? "slDLSSGSetOptions(on)" : "slDLSSGSetOptions(off)", result);
        return false;
    }
    if (generated != generation.active && generation.transitionsLogged < 8) {
        ++generation.transitionsLogged;
        if (generated) std::fprintf(stderr, "[playroom-fg] mode=%ux\n", generated + 1);
        else std::fprintf(stderr, "[playroom-fg] mode=off\n");
    }
    generation.active = generated;
    generation.format = format;
    return true;
}

uint32_t SupportedGeneration(const FrameFormat& format) {
    if (generation.supportedFrames) return *generation.supportedFrames;
    sl::DLSSGState state {};
    const auto options = Options(format, 0);
    if (const auto result = generation.getState(viewport, state, &options); result != sl::Result::eOk) {
        ReportFailure("slDLSSGGetState(preflight)", result);
        return 0;
    }
    const auto requested = RequestedGeneration();
    const auto available = std::min(format.output.width, format.output.height) >= state.minWidthOrHeight ?
                               state.numFramesToGenerateMax : 0u;
    const auto selected = std::min(available, requested);
    generation.supportedFrames = selected;
    if (selected) {
        std::fprintf(stderr, "[playroom-fg] requested=%ux available=%ux selected=%ux\n",
                     requested + 1, available + 1, selected + 1);
    } else {
        std::fprintf(stderr, "[playroom-fg] requested=%ux unavailable for %ux%u; mode=off\n",
                     requested + 1, format.output.width, format.output.height);
    }
    return selected;
}

bool ValidImage(const PlayroomFgImage& input, vk::Format format, vk::Extent2D extent) {
    const auto& image = input.image;
    return image.image && input.view && image.format == format &&
           image.state.layout == vk::ImageLayout::eShaderReadOnlyOptimal &&
           image.extent == vk::Extent3D {extent.width, extent.height, 1} &&
           image.mip_levels == 1 && image.layers == 1 && image.samples == 1 &&
           (image.usage & vk::ImageUsageFlagBits::eSampled);
}

sl::Resource TaggedImage(const PlayroomFgImage& input) {
    const auto& image = input.image;
    sl::Resource resource(sl::ResourceType::eTex2d, static_cast<VkImage>(image.image), nullptr,
                          static_cast<VkImageView>(input.view), static_cast<uint32_t>(image.state.layout));
    resource.width = image.extent.width;
    resource.height = image.extent.height;
    resource.nativeFormat = static_cast<uint32_t>(image.format);
    resource.mipLevels = image.mip_levels;
    resource.arrayLayers = image.layers;
    resource.flags = static_cast<VkImageCreateFlags>(image.flags);
    resource.usage = static_cast<VkImageUsageFlags>(image.usage);
    return resource;
}

sl::Result TagInputs(const sl::FrameToken& token, const PlayroomFgFrame* frame) {
    const auto lifetime = sl::ResourceLifecycle::eValidUntilPresent;
    if (!frame) {
        const sl::ResourceTag clear[] = {
            {nullptr, sl::kBufferTypeDepth, lifetime},
            {nullptr, sl::kBufferTypeMotionVectors, lifetime},
        };
        return generation.setTags(token, viewport, clear, static_cast<uint32_t>(std::size(clear)), nullptr);
    }
    auto depth = TaggedImage(frame->depth);
    auto motion = TaggedImage(frame->motion);
    const sl::Extent full {0, 0, frame->metadata.render_extent.width, frame->metadata.render_extent.height};
    const sl::ResourceTag tags[] = {
        {&depth, sl::kBufferTypeDepth, lifetime, &full},
        {&motion, sl::kBufferTypeMotionVectors, lifetime, &full},
    };
    return generation.setTags(token, viewport, tags, static_cast<uint32_t>(std::size(tags)), nullptr);
}

std::filesystem::path PluginDirectory() {
    if (const auto* overridePath = _wgetenv(L"PLAYROOM_STREAMLINE_DIR"); overridePath && *overridePath) {
        return std::filesystem::path(overridePath);
    }
    std::array<wchar_t, 32768> filename{};
    const DWORD size = GetModuleFileNameW(nullptr, filename.data(), static_cast<DWORD>(filename.size()));
    if (!size || size >= filename.size()) return {};
    return std::filesystem::path(filename.data()).parent_path() / L"streamline";
}

void LogNvidia(sl::LogType type, const char* message) {
    if (type != sl::LogType::eInfo && message) {
        std::fprintf(stderr, "[playroom-fg] NVIDIA: %s\n", message);
    }
}

}

PFN_vkGetInstanceProcAddr Initialize() {
    if (RequestedGeneration() == 0) return nullptr;

    const auto directory = PluginDirectory();
    if (!directory.is_absolute()) {
        Report("an absolute path to Streamline 2.14.1 is required; keeping the system loader");
        return nullptr;
    }
    constexpr const wchar_t* requiredDlls[] = {
        L"sl.interposer.dll", L"sl.common.dll", L"sl.dlss_g.dll", L"sl.pcl.dll",
        L"sl.reflex.dll", L"nvngx_dlssg.dll", L"NvLowLatencyVk.dll",
    };
    for (const auto* dll : requiredDlls) {
        if (!VerifyNvidiaSignature(directory / dll)) {
            std::fprintf(stderr, "[playroom-fg] missing or untrusted NVIDIA signature for %ls; "
                                 "keeping the system loader\n", dll);
            return nullptr;
        }
    }

    const auto path = directory / L"sl.interposer.dll";
    auto module = LoadLibraryExW(path.c_str(), nullptr,
                                 LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!module) {
        Report("could not load the verified interposer; keeping the system loader");
        return nullptr;
    }
    const auto init = Export<PFun_slInit>(module, "slInit");
    const auto shutdown = Export<PFun_slShutdown>(module, "slShutdown");
    const auto requirements = Export<PFun_slGetFeatureRequirements>(module, "slGetFeatureRequirements");
    const auto supported = Export<PFun_slIsFeatureSupported>(module, "slIsFeatureSupported");
    const auto loaded = Export<PFun_slIsFeatureLoaded>(module, "slIsFeatureLoaded");
    const auto loader = Export<std::remove_pointer_t<PFN_vkGetInstanceProcAddr>>(module, "vkGetInstanceProcAddr");
    if (!init || !shutdown || !requirements || !supported || !loaded || !loader) {
        FreeLibrary(module);
        Report("interposer exports do not match the SDK; keeping the system loader");
        return nullptr;
    }

    runtime.pluginPath = directory.wstring();
    static const wchar_t* pluginPaths[] = {runtime.pluginPath.c_str()};
    static constexpr sl::Feature features[] = {sl::kFeatureDLSS_G, sl::kFeatureReflex, sl::kFeaturePCL};
    sl::Preferences preferences{};
    preferences.pathsToPlugins = pluginPaths;
    preferences.numPathsToPlugins = 1;
    preferences.logMessageCallback = LogNvidia;
    preferences.flags = sl::PreferenceFlags::eDisableCLStateTracking |
                        sl::PreferenceFlags::eUseFrameBasedResourceTagging;
    preferences.featuresToLoad = features;
    preferences.numFeaturesToLoad = static_cast<uint32_t>(std::size(features));
    preferences.engine = sl::EngineType::eCustom;
    preferences.engineVersion = "1.0";
    preferences.projectId = "8dbc07bd-13db-4335-8f4c-05a93331f3cf";
    preferences.renderAPI = sl::RenderAPI::eVulkan;
    const auto initResult = init(preferences, sl::kSDKVersion);
    if (initResult != sl::Result::eOk) {
        std::fprintf(stderr, "[playroom-fg] slInit=%d; keeping the system loader\n", static_cast<int>(initResult));
        FreeLibrary(module);
        return nullptr;
    }
    sl::FeatureRequirements needed{};
    const auto needResult = requirements(sl::kFeatureDLSS_G, needed);
    if (needResult != sl::Result::eOk || !(needed.flags & sl::FeatureRequirementFlags::eVulkanSupported)) {
        std::fprintf(stderr, "[playroom-fg] DLSS-G Vulkan requirements=%d; keeping the system loader\n",
                     static_cast<int>(needResult));
        shutdown();
        FreeLibrary(module);
        return nullptr;
    }

    const auto utf8 = path.u8string();
    runtime.loaderPath.assign(reinterpret_cast<const char*>(utf8.data()), utf8.size());
    runtime.loader = loader;
    runtime.interposer = module;
    runtime.shutdown = shutdown;
    runtime.supported = supported;
    runtime.loaded = loaded;
    std::fprintf(stderr, "[playroom-fg] selected the verified Streamline 2.14.1 Vulkan loader; "
                         "DLSS-G queues graphics=%u compute=%u optical-flow=%u; generation remains off\n",
                 needed.vkNumGraphicsQueuesRequired, needed.vkNumComputeQueuesRequired,
                 needed.vkNumOpticalFlowQueuesRequired);
    return loader;
}

const char* LoaderPath(PFN_vkGetInstanceProcAddr* expected) {
    if (expected) *expected = runtime.loader;
    return runtime.loader ? runtime.loaderPath.c_str() : nullptr;
}

void ReportAdapter(VkPhysicalDevice device) {
    if (!runtime.loader || !device) return;
    sl::AdapterInfo adapter{};
    adapter.vkPhysicalDevice = device;
    bool adapterReady = true;
    for (const auto feature : {sl::kFeatureDLSS_G, sl::kFeatureReflex, sl::kFeaturePCL}) {
        bool loaded = false;
        const auto supportResult = runtime.supported(feature, adapter);
        const auto loadResult = runtime.loaded(feature, loaded);
        adapterReady &= supportResult == sl::Result::eOk && loadResult == sl::Result::eOk && loaded;
        std::fprintf(stderr, "[playroom-fg] feature=%u support=%d load_query=%d loaded=%d\n",
                     feature, static_cast<int>(supportResult), static_cast<int>(loadResult), loaded);
    }
    if ((RequestedGeneration() != 0) && adapterReady) {
        char title[16] {};
        char version[16] {};
        adapterReady = Loader::SystemContentParamSfoGetString("TITLE_ID", title, sizeof(title)) &&
                       Loader::SystemContentParamSfoGetString("APP_VER", version, sizeof(version)) &&
                       std::string_view(title) == "PPSA01325" && std::string_view(version) == "01.905.000";
        if (!adapterReady) Report("frame generation requires PPSA01325 version 01.905.000");
    }
    generation.adapterReady.store(adapterReady, std::memory_order_release);
}

bool WantsFrameGeneration() noexcept {
    return RequestedGeneration() != 0 && generation.adapterReady.load(std::memory_order_acquire) &&
           !generation.failed.load(std::memory_order_relaxed);
}

void ResetFrameGeneration() noexcept {
    generation.camera.reset();
    if (generation.active && generation.format && !ApplyMode(*generation.format, false)) {
        generation.failed.store(true, std::memory_order_relaxed);
    }
}

bool BeforePresent(const PlayroomFgFrame& frame, const PlayroomFgSwapchainInfo& swapchain) noexcept {
    const auto render = frame.metadata.render_extent;
    if (!WantsFrameGeneration() || (!swapchain.focused && !TagDryRun()) ||
        !frame.valid || frame.producer_tick == 0 || render.width == 0 || render.height == 0 ||
        swapchain.extent.width == 0 || swapchain.extent.height == 0 || swapchain.image_count < 2 ||
        swapchain.format == vk::Format::eUndefined ||
        !ValidImage(frame.motion, vk::Format::eR16G16Sfloat, render) ||
        !ValidImage(frame.depth, vk::Format::eD32SfloatS8Uint, render) || !BindFrameGeneration()) {
        ResetFrameGeneration();
        return false;
    }

    const FrameFormat format {swapchain.extent, render, swapchain.format, swapchain.image_count};
    if (generation.format != format) {
        ResetFrameGeneration();
        generation.supportedFrames.reset();
        if (generation.active || !ApplyMode(format, false)) return false;
    }
    sl::Constants constants {};
    const auto camera = SetCameraConstants(frame.metadata, generation.camera, constants);
    if (!camera || constants.reset == sl::Boolean::eTrue) {
        ResetFrameGeneration();
        if (generation.active) return false;
        if (!camera) {
            ReportFailure("validate camera constants", sl::Result::eErrorInvalidParameter);
            return false;
        }
    }

    sl::FrameToken* token = nullptr;
    const auto index = ++generation.frameIndex;
    if (const auto result = generation.tokenFor(token, &index); result != sl::Result::eOk || !token) {
        ReportFailure("slGetNewFrameToken", result);
        ResetFrameGeneration();
        return false;
    }
    const auto cancel = [&](const char* stage, sl::Result result) {
        ReportFailure(stage, result);
        TagInputs(*token, nullptr);
        ResetFrameGeneration();
        return false;
    };
    if (const auto result = generation.setConstants(constants, *token, viewport); result != sl::Result::eOk) {
        return cancel("slSetConstants", result);
    }
    if (const auto result = TagInputs(*token, &frame); result != sl::Result::eOk) {
        return cancel("slSetTagForFrame", result);
    }
    const auto generated = SupportedGeneration(format);
    if (!TagDryRun()) {
        if (const auto result = generation.reflexSleep(*token); result != sl::Result::eOk) {
            return cancel("slReflexSleep", result);
        }
        if (constants.reset != sl::Boolean::eTrue && generated != 0 && !ApplyMode(format, generated)) {
            return cancel("configure frame generation", sl::Result::eErrorInvalidState);
        }
    }
    if (const auto result = generation.marker(sl::PCLMarker::ePresentStart, *token);
        result != sl::Result::eOk) {
        return cancel("slPCLSetMarker(PresentStart)", result);
    }
    generation.token = token;
    generation.camera = camera;
    if (++generation.taggedFrames <= 4) {
        std::fprintf(stderr, "[playroom-fg] tagged draw_flip=%" PRIu64 " token=%u reset=%d mode=%s "
                             "near=%.5f far=%.2f stream_jitter=(%.3f,%.3f)\n",
                     frame.metadata.draw_flip, index, constants.reset == sl::Boolean::eTrue,
                     generation.active ? "on" : "off", constants.cameraNear, constants.cameraFar,
                     constants.jitterOffset.x, constants.jitterOffset.y);
    }
    return true;
}

PlayroomFgLease AfterPresent(bool presented) noexcept {
    if (!generation.token) return {};
    const auto result = generation.marker(sl::PCLMarker::ePresentEnd, *generation.token);
    generation.token = nullptr;
    if (result != sl::Result::eOk) ReportFailure("slPCLSetMarker(PresentEnd)", result);
    if (presented) ++generation.successfulPresents;
    PlayroomFgLease lease {};
    if (generation.active) {
        sl::DLSSGState state {};
        const auto status = generation.getState(viewport, state, nullptr);
        if (status == sl::Result::eOk) {
            lease = {vk::Semaphore(static_cast<VkSemaphore>(state.inputsProcessingCompletionFence)),
                     state.lastPresentInputsProcessingCompletionFenceValue};
            generation.displayedFrames += state.numFramesActuallyPresented;
            if (presented) ++generation.activePresents;
            if (presented && generation.periodicReports < 8 &&
                (generation.activePresents == 1 || generation.activePresents % 120 == 0)) {
                ++generation.periodicReports;
                std::fprintf(stderr, "[playroom-fg] status=0x%x SDK-presented=%" PRIu64
                                     " generated-mode-source-presents=%" PRIu64 " tagged-source-presents=%u lease=%d\n",
                             static_cast<unsigned>(state.status), generation.displayedFrames,
                             generation.activePresents, generation.successfulPresents,
                             static_cast<int>(lease.semaphore != nullptr));
            }
            if (state.status != sl::DLSSGStatus::eOk) {
                if (generation.statusErrorsLogged < 8) {
                    ++generation.statusErrorsLogged;
                    std::fprintf(stderr, "[playroom-fg] resetting after DLSS-G status=0x%x\n",
                                 static_cast<unsigned>(state.status));
                }
                ResetFrameGeneration();
            }
        } else {
            ReportFailure("slDLSSGGetState(post-present)", status);
            generation.failed.store(true, std::memory_order_relaxed);
            ResetFrameGeneration();
        }
    }
    if (!presented || result != sl::Result::eOk) ResetFrameGeneration();
    return lease;
}

void Shutdown() {
    if (!runtime.shutdown) return;
    generation.adapterReady.store(false, std::memory_order_release);
    ResetFrameGeneration();
    const auto result = runtime.shutdown();
    runtime.shutdown = nullptr;
    std::fprintf(stderr, "[playroom-fg] slShutdown=%d\n", static_cast<int>(result));
}

}

#endif
