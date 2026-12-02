// SPDX-License-Identifier: GPL-2.0-only
// Adapted from KytyPS5's DualSense Bluetooth audio and speaker routing (GPL-2.0-only):
// https://github.com/biggsymobile-png/KytyPS5/blob/c1b93c0ca1fbc776a09456c0203aa5dde22688c8/src/libs/dualSenseBluetooth.cpp
// https://github.com/biggsymobile-png/KytyPS5/blob/c1b93c0ca1fbc776a09456c0203aa5dde22688c8/src/libs/dualSenseHaptics.cpp
// Speaker mute controls adapted from AstroHybrid's Kyty patch 0036 (GPL-2.0-only):
// https://github.com/imnotsharingmyname/pcportastrobot/blob/aea611db3bab1c52f15cef29f432860979b4bdd1/Source/kyty-hybrid/0036-feat-hybrid-Bluetooth-DualSense-speaker-haptics-brid.patch

#ifndef CORE_LIBS_PRX_LIBSCEVIDEOOUT_DUALSENSEBLUETOOTHSPEAKER_HPP
#define CORE_LIBS_PRX_LIBSCEVIDEOOUT_DUALSENSEBLUETOOTHSPEAKER_HPP

#include "prx/libSceVideoOut/include/DualSenseHaptics.hpp"
#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <memory>
#include <opus.h>
#include <span>

namespace DualSenseBluetoothSpeaker {

constexpr int SourceRate = 48'000;
constexpr int PcmRate = 45'000;
constexpr int OpusRate = 48'000;
constexpr int OpusChannels = 2;
constexpr int OpusFrames = 480;
constexpr int OpusBytes = 200;
constexpr int OpusBitrate = OpusBytes * 8 * OpusRate / OpusFrames;
constexpr std::size_t PacketsPerReport = 2;
constexpr std::size_t FramesPerReport = PacketsPerReport * OpusFrames;
constexpr std::uint32_t SourceFramesPerReport = FramesPerReport * SourceRate / PcmRate;
constexpr std::uint8_t HapticBlocksPerReport = 2;
constexpr std::size_t HapticBytes = HapticBlocksPerReport * DualSenseHaptics::SamplesBytes;
constexpr std::chrono::nanoseconds ReportInterval{1'000'000'000LL * FramesPerReport / PcmRate};
constexpr std::size_t ReportBytes = 547;
using Packet = std::array<std::uint8_t, PacketsPerReport * OpusBytes>;

class Encoder {
public:
    Encoder() {
        int result = OPUS_OK;
        encoder.reset(opus_encoder_create(OpusRate, OpusChannels, OPUS_APPLICATION_AUDIO, &result));
        if (!encoder || result != OPUS_OK ||
            opus_encoder_ctl(encoder.get(), OPUS_SET_BITRATE(OpusBitrate)) != OPUS_OK ||
            opus_encoder_ctl(encoder.get(), OPUS_SET_VBR(0)) != OPUS_OK ||
            opus_encoder_ctl(encoder.get(), OPUS_SET_COMPLEXITY(0)) != OPUS_OK) {
            encoder.reset();
        }
    }

    bool Ready() const noexcept { return encoder != nullptr; }

    bool Encode(std::span<const float, FramesPerReport> mono, Packet& output) {
        if (!Ready()) return false;

        std::array<float, OpusFrames * OpusChannels> stereo;
        for (std::size_t packet = 0; packet < PacketsPerReport; ++packet) {
            for (std::size_t frame = 0; frame < OpusFrames; ++frame) {
                const float input = mono[packet * OpusFrames + frame];
                const float sample = std::isfinite(input) ? std::clamp(input, -1.0f, 1.0f) : 0.0f;
                stereo[frame * OpusChannels] = sample;
                stereo[frame * OpusChannels + 1] = sample;
            }
            if (opus_encode_float(encoder.get(), stereo.data(), OpusFrames, output.data() + packet * OpusBytes, OpusBytes) != OpusBytes) {
                return false;
            }
        }
        return true;
    }

private:
    std::unique_ptr<OpusEncoder, decltype(&opus_encoder_destroy)> encoder{nullptr, opus_encoder_destroy};
};

inline std::array<std::uint8_t, ReportBytes> AudioReport(std::uint8_t sequence, std::uint8_t counter,
    std::span<const std::int8_t, HapticBytes> haptics, const Packet& opus) {
    std::array<std::uint8_t, ReportBytes> report{};
    report[0] = 0x39;
    report[1] = static_cast<std::uint8_t>((sequence & 0x0f) << 4);
    report[2] = 0x91;
    report[3] = 6;
    report[4] = 0x7e;
    std::fill_n(report.begin() + 5, 4, 48);
    report[9] = counter;
    report[10] = 0xd2;
    report[11] = DualSenseHaptics::SamplesBytes;
    std::memcpy(report.data() + 12, haptics.data(), haptics.size());
    report[140] = 0xd3;
    report[141] = OpusBytes;
    std::copy(opus.begin(), opus.end(), report.begin() + 142);
    DualSenseHaptics::Sign(report);
    return report;
}

inline std::array<std::uint8_t, DualSenseHaptics::PowerReportBytes> ControlReport(std::uint8_t sequence, bool speaker) {
    auto report = DualSenseHaptics::PowerReport(sequence);
    report[3] = 0x80;
    report[4] |= 0x82;
    if (speaker) {
        report[3] |= 0x20;
        report[8] = 0x64;
        report[10] = 0x30;
        report[12] = 0x10;
        report[40] = 0x02;
    }
    DualSenseHaptics::Sign(report);
    return report;
}

} // namespace DualSenseBluetoothSpeaker

#endif
