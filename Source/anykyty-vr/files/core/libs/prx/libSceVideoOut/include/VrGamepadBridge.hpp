#ifndef CORE_LIBS_PRX_LIBSCEVIDEOOUT_INCLUDE_VRGAMEPADBRIDGE_HPP
#define CORE_LIBS_PRX_LIBSCEVIDEOOUT_INCLUDE_VRGAMEPADBRIDGE_HPP

#include "prx/libSceAgcDriver/Execution/include/Driver.hpp"
#include "prx/libScePad/include/PadInputTypes.hpp"
#include "prx/libScePad/include/PadState.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdlib>

namespace VideoOutVrGamepad {

inline constexpr float STICK_DEADZONE    = 0.12f;
inline constexpr float TRIGGER_DEADZONE  = 0.05f;
inline constexpr float SQUEEZE_THRESHOLD = 0.50f;
inline constexpr float DPAD_THRESHOLD    = 0.55f;
inline constexpr float kGravity          = 9.80665f;

inline bool Enabled() {
    static const bool enabled = [] {
        if (const char* v = std::getenv("KYTY_VR_CONTROLLERS"); v != nullptr && v[0] == '0') {
            return false;
        }
        if (const char* v = std::getenv("ASTROHYBRID_VR_CONTROLLERS"); v != nullptr && v[0] == '0') {
            return false;
        }
        return true;
    }();
    return enabled;
}

inline std::uint8_t FloatToTriggerByte(float value) {
    if (value <= TRIGGER_DEADZONE) {
        return 0;
    }
    const float scaled = std::clamp((value - TRIGGER_DEADZONE) / (1.0f - TRIGGER_DEADZONE), 0.0f, 1.0f);
    return static_cast<std::uint8_t>(scaled * 255.0f + 0.5f);
}

inline void ApplyRadialDeadzone(float raw_x, float raw_y, std::uint8_t& out_x, std::uint8_t& out_y) {
    const float mag = std::sqrt(raw_x * raw_x + raw_y * raw_y);
    if (mag <= STICK_DEADZONE || !std::isfinite(mag)) {
        out_x = 128;
        out_y = 128;
        return;
    }
    const float scaled_mag = std::clamp((mag - STICK_DEADZONE) / (1.0f - STICK_DEADZONE), 0.0f, 1.0f);
    const float nx         = (raw_x / mag) * scaled_mag;
    const float ny         = (raw_y / mag) * scaled_mag;
    out_x = static_cast<std::uint8_t>(std::clamp(nx * 127.5f + 128.0f, 0.0f, 255.0f) + 0.5f);
    out_y = static_cast<std::uint8_t>(std::clamp(128.0f - ny * 127.5f, 0.0f, 255.0f) + 0.5f);
}

inline int StickDeflectionSq(std::uint8_t x, std::uint8_t y) {
    const int dx = static_cast<int>(x) - 128;
    const int dy = static_cast<int>(y) - 128;
    return dx * dx + dy * dy;
}

inline void MergeStick(std::uint8_t& pad_x, std::uint8_t& pad_y, std::uint8_t vr_x, std::uint8_t vr_y) {
    if (StickDeflectionSq(vr_x, vr_y) > StickDeflectionSq(pad_x, pad_y)) {
        pad_x = vr_x;
        pad_y = vr_y;
    }
}

inline bool TiltEnabled() {
    static const bool enabled = [] {
        if (const char* v = std::getenv("KYTY_VR_TILT"); v != nullptr && v[0] == '0') {
            return false;
        }
        if (const char* v = std::getenv("ASTROHYBRID_VR_TILT"); v != nullptr && v[0] == '0') {
            return false;
        }
        return true;
    }();
    return enabled;
}

inline float TiltScale() {
    static const float scale = [] {
        const char* v = std::getenv("ASTROHYBRID_VR_TILT_SCALE");
        if (v == nullptr || v[0] == '\0') {
            return 1.0f;
        }
        char*       end    = nullptr;
        const float parsed = std::strtof(v, &end);
        if (end == v || !std::isfinite(parsed) || parsed <= 0.0f) {
            return 1.0f;
        }
        return std::clamp(parsed, 0.25f, 3.0f);
    }();
    return scale;
}

using Vec3 = std::array<float, 3>;
using Quat = std::array<float, 4>; // x, y, z, w

inline Quat NormalizeQuat(const Quat& q) {
    const float len_sq = q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3];
    if (!std::isfinite(len_sq) || len_sq <= 1e-12f) {
        return {0.0f, 0.0f, 0.0f, 1.0f};
    }
    const float inv = 1.0f / std::sqrt(len_sq);
    return {q[0] * inv, q[1] * inv, q[2] * inv, q[3] * inv};
}

inline Quat QuatConjugate(const Quat& q) {
    return {-q[0], -q[1], -q[2], q[3]};
}

inline Quat QuatMultiply(const Quat& a, const Quat& b) {
    return {a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]};
}

inline Vec3 QuatRotate(const Quat& q, const Vec3& v) {
    const Vec3 t {2.0f * (q[1] * v[2] - q[2] * v[1]), 2.0f * (q[2] * v[0] - q[0] * v[2]),
                  2.0f * (q[0] * v[1] - q[1] * v[0])};
    return {v[0] + q[3] * t[0] + (q[1] * t[2] - q[2] * t[1]),
            v[1] + q[3] * t[1] + (q[2] * t[0] - q[0] * t[2]),
            v[2] + q[3] * t[2] + (q[0] * t[1] - q[1] * t[0])};
}

inline Quat ShortestArcQuat(const Quat& q) {
    return q[3] < 0.0f ? Quat {-q[0], -q[1], -q[2], -q[3]} : q;
}

inline Quat ExtractYawQuat(const Quat& raw) {
    const Quat  q        = NormalizeQuat(raw);
    const Vec3  fwd      = QuatRotate(q, {0.0f, 0.0f, -1.0f});
    const float horiz_sq = fwd[0] * fwd[0] + fwd[2] * fwd[2];
    if (horiz_sq > 1e-4f) {
        const float yaw = std::atan2(-fwd[0], -fwd[2]);
        return {0.0f, std::sin(yaw * 0.5f), 0.0f, std::cos(yaw * 0.5f)};
    }
    return NormalizeQuat({0.0f, q[1], 0.0f, q[3]});
}

inline Quat ScaleRotationQuat(const Quat& raw, float scale) {
    const Quat q = ShortestArcQuat(NormalizeQuat(raw));
    if (std::fabs(scale - 1.0f) <= 1e-4f) {
        return q;
    }
    const float v_len = std::sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2]);
    if (v_len <= 1e-6f) {
        return {0.0f, 0.0f, 0.0f, 1.0f};
    }
    const float half_angle = std::atan2(v_len, q[3]);
    const float clamped    = std::clamp(half_angle * scale, -1.5707963f, 1.5707963f);
    const float k          = std::sin(clamped) / v_len;
    return {q[0] * k, q[1] * k, q[2] * k, std::cos(clamped)};
}

struct MotionSample {
    bool  valid               = false;
    bool  rezero_chord_active = false;
    float orientation[4]      = {0.0f, 0.0f, 0.0f, 1.0f};
    float accel[3]            = {0.0f, kGravity, 0.0f};
    float gyro[3]             = {0.0f, 0.0f, 0.0f};
};

class MotionTracker {
public:
    [[nodiscard]] MotionSample Update(const AgcDriver::VrControllerData& left,
                                      const AgcDriver::VrControllerData& right,
                                      const AgcDriver::VrPoseData&       head,
                                      std::uint64_t                      timestamp_us,
                                      bool                               motion_enabled = true) {
        MotionSample sample {};
        if (!Enabled() || !TiltEnabled() || !motion_enabled) {
            m_prev_valid       = false;
            m_prev_rezero_down = false;
            return sample;
        }

        const bool l_conn    = left.connected;
        const bool r_conn    = right.connected;
        const bool l_squeeze = l_conn && left.squeeze > SQUEEZE_THRESHOLD;
        const bool r_squeeze = r_conn && right.squeeze > SQUEEZE_THRESHOLD;
        const bool l_click   = l_conn && left.stickClick;
        const bool r_click   = r_conn && right.stickClick;
        const bool l_menu    = l_conn && left.menu;

        const bool touchpad_chord  = (l_squeeze && l_menu) || (l_click && r_click);
        const bool rezero_down     = !touchpad_chord && r_squeeze && r_click;
        sample.rezero_chord_active = rezero_down;

        const AgcDriver::VrControllerData* active_ctrl = nullptr;
        int                                active_hand = -1;
        if (r_conn && right.pose.valid) {
            active_ctrl = &right;
            active_hand = 1;
        } else if (l_conn && left.pose.valid) {
            active_ctrl = &left;
            active_hand = 0;
        }

        if (active_ctrl == nullptr) {
            m_prev_valid          = false;
            m_active_hand         = -1;
            m_prev_sample_time_ns = 0;
            m_cached_gyro         = {};
            m_prev_rezero_down    = rezero_down;
            return sample;
        }

        if (active_hand != m_active_hand) {
            m_active_hand         = active_hand;
            m_prev_valid          = false;
            m_prev_sample_time_ns = 0;
            m_cached_gyro         = {};
        }

        const Quat q_ctrl = NormalizeQuat(
            {active_ctrl->pose.orientation[0], active_ctrl->pose.orientation[1],
             active_ctrl->pose.orientation[2], active_ctrl->pose.orientation[3]});

        if (head.valid && !m_has_head_ref) {
            m_ref_quat = ExtractYawQuat({head.orientation[0], head.orientation[1],
                                         head.orientation[2], head.orientation[3]});
            m_has_head_ref   = true;
            m_has_custom_ref = false;
            m_prev_valid     = false;
            m_cached_gyro    = {};
        }

        if (rezero_down && !m_prev_rezero_down) {
            m_ref_quat       = q_ctrl;
            m_has_custom_ref = true;
            m_prev_valid     = false;
            m_cached_gyro    = {};
        }
        m_prev_rezero_down = rezero_down;

        const float scale = TiltScale();
        const Quat  q_rel = QuatMultiply(QuatConjugate(m_ref_quat), q_ctrl);
        const Quat  q_pad = ScaleRotationQuat(q_rel, scale);
        const Vec3  accel = QuatRotate(QuatConjugate(q_pad), {0.0f, kGravity, 0.0f});

        constexpr std::uint64_t max_interval_us = 100000;
        Vec3                    gyro            = m_cached_gyro;
        if (active_ctrl->angularVelValid &&
            std::isfinite(active_ctrl->angularVelocity[0]) &&
            std::isfinite(active_ctrl->angularVelocity[1]) &&
            std::isfinite(active_ctrl->angularVelocity[2])) {
            const Vec3 local_w = QuatRotate(
                QuatConjugate(q_ctrl), {active_ctrl->angularVelocity[0],
                                        active_ctrl->angularVelocity[1],
                                        active_ctrl->angularVelocity[2]});
            gyro                  = {local_w[0] * scale, local_w[1] * scale, local_w[2] * scale};
            m_cached_gyro         = gyro;
            m_last_fresh_poll_us  = timestamp_us;
            m_prev_pad_quat       = q_pad;
            m_prev_time_us        = timestamp_us;
            m_prev_sample_time_ns = active_ctrl->sampleTimeNs;
            m_prev_valid          = true;
        } else if (active_ctrl->sampleTimeNs != 0) {
            if (active_ctrl->sampleTimeNs != m_prev_sample_time_ns) {
                gyro = {};
                if (m_prev_valid && m_prev_sample_time_ns != 0 &&
                    active_ctrl->sampleTimeNs > m_prev_sample_time_ns &&
                    (active_ctrl->sampleTimeNs - m_prev_sample_time_ns) <= 100000000ULL) {
                    const float dt = std::clamp(
                        static_cast<float>(active_ctrl->sampleTimeNs - m_prev_sample_time_ns) * 1e-9f,
                        0.001f, 0.1f);
                    const Quat delta =
                        ShortestArcQuat(QuatMultiply(QuatConjugate(m_prev_pad_quat), q_pad));
                    const float v_len = std::sqrt(delta[0] * delta[0] + delta[1] * delta[1] +
                                                  delta[2] * delta[2]);
                    if (v_len > 1e-6f) {
                        const float rate = (2.0f * std::atan2(v_len, delta[3])) / (dt * v_len);
                        gyro             = {delta[0] * rate, delta[1] * rate, delta[2] * rate};
                    }
                }
                m_cached_gyro         = gyro;
                m_last_fresh_poll_us  = timestamp_us;
                m_prev_pad_quat       = q_pad;
                m_prev_sample_time_ns = active_ctrl->sampleTimeNs;
                m_prev_time_us        = timestamp_us;
                m_prev_valid          = true;
            } else if (m_last_fresh_poll_us != 0 && timestamp_us > m_last_fresh_poll_us &&
                       (timestamp_us - m_last_fresh_poll_us) > max_interval_us) {
                gyro          = {};
                m_cached_gyro = {};
            }
        }

        sample.valid          = true;
        sample.orientation[0] = q_pad[0];
        sample.orientation[1] = q_pad[1];
        sample.orientation[2] = q_pad[2];
        sample.orientation[3] = q_pad[3];
        sample.accel[0]       = accel[0];
        sample.accel[1]       = accel[1];
        sample.accel[2]       = accel[2];
        sample.gyro[0]        = gyro[0];
        sample.gyro[1]        = gyro[1];
        sample.gyro[2]        = gyro[2];
        return sample;
    }

private:
    Quat          m_ref_quat {0.0f, 0.0f, 0.0f, 1.0f};
    Quat          m_prev_pad_quat {0.0f, 0.0f, 0.0f, 1.0f};
    Vec3          m_cached_gyro {};
    std::uint64_t m_prev_time_us        = 0;
    std::uint64_t m_prev_sample_time_ns = 0;
    std::uint64_t m_last_fresh_poll_us  = 0;
    int           m_active_hand         = -1;
    bool          m_has_head_ref        = false;
    bool          m_has_custom_ref      = false;
    bool          m_prev_valid          = false;
    bool          m_prev_rezero_down    = false;
};

struct MergeResult {
    bool any_connected = false;
    bool active_input  = false;
};

inline MergeResult MergeIntoPadInputState(PadInputState& state,
                                          const AgcDriver::VrControllerData& left,
                                          const AgcDriver::VrControllerData& right,
                                          const MotionSample* motion = nullptr) {
    MergeResult result {};
    if (!left.connected && !right.connected) {
        return result;
    }
    result.any_connected = true;

    const bool l_conn    = left.connected;
    const bool r_conn    = right.connected;
    const bool l_squeeze = l_conn && left.squeeze > SQUEEZE_THRESHOLD;
    const bool r_squeeze = r_conn && right.squeeze > SQUEEZE_THRESHOLD;
    const bool l_click   = l_conn && left.stickClick;
    const bool r_click   = r_conn && right.stickClick;
    const bool l_menu    = l_conn && left.menu;

    const bool touchpad_chord = (l_squeeze && l_menu) || (l_click && r_click);
    const bool dpad_chord =
        !touchpad_chord && l_click &&
        (std::fabs(left.stickX) > DPAD_THRESHOLD || std::fabs(left.stickY) > DPAD_THRESHOLD);
    const bool rezero_chord = !touchpad_chord && r_squeeze && r_click;

    std::uint32_t vr_buttons = 0;
    if (touchpad_chord) {
        vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::TouchPad);
        if (!state.touch[0].active) {
            state.touch[0] = {true, kTouchPadWidth / 2, kTouchPadHeight / 2, 0};
        }
    }
    if (dpad_chord) {
        if (left.stickY > DPAD_THRESHOLD)  vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Up);
        if (left.stickY < -DPAD_THRESHOLD) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Down);
        if (left.stickX < -DPAD_THRESHOLD) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Left);
        if (left.stickX > DPAD_THRESHOLD)  vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Right);
    }

    if (l_conn) {
        if (left.primary)   vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Circle);
        if (left.secondary) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Triangle);
        if (l_squeeze && !(touchpad_chord && l_menu)) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::L1);
        if (l_menu && !touchpad_chord)                vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Options);
        if (l_click && !touchpad_chord && !dpad_chord) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::L3);
    }
    if (r_conn) {
        if (right.primary)   vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Cross);
        if (right.secondary) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::Square);
        if (r_squeeze && !rezero_chord)                vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::R1);
        if (r_click && !touchpad_chord && !rezero_chord) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::R3);
    }

    const std::uint8_t vr_l2 = l_conn ? FloatToTriggerByte(left.trigger) : 0;
    const std::uint8_t vr_r2 = r_conn ? FloatToTriggerByte(right.trigger) : 0;
    if (vr_l2 > 0) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::L2);
    if (vr_r2 > 0) vr_buttons |= static_cast<std::uint32_t>(Pad::PadButton::R2);
    state.analogButtonsL2 = std::max(state.analogButtonsL2, vr_l2);
    state.analogButtonsR2 = std::max(state.analogButtonsR2, vr_r2);

    std::uint8_t vr_lx = 128, vr_ly = 128;
    std::uint8_t vr_rx = 128, vr_ry = 128;
    if (l_conn && !dpad_chord) {
        ApplyRadialDeadzone(left.stickX, left.stickY, vr_lx, vr_ly);
        MergeStick(state.sticks[0], state.sticks[1], vr_lx, vr_ly);
    }
    if (r_conn) {
        ApplyRadialDeadzone(right.stickX, right.stickY, vr_rx, vr_ry);
        MergeStick(state.sticks[2], state.sticks[3], vr_rx, vr_ry);
    }

    if (motion != nullptr && motion->valid) {
        state.hasMotion      = true;
        state.hasOrientation = true;
        for (int i = 0; i < 4; ++i) state.orientation[i] = motion->orientation[i];
        for (int i = 0; i < 3; ++i) {
            state.accel[i] = motion->accel[i];
            state.gyro[i]  = motion->gyro[i];
        }
    }

    state.buttons |= vr_buttons;
    if (state.deviceKind == 0) state.deviceKind = 1;
    result.active_input = vr_buttons != 0 || vr_l2 > 0 || vr_r2 > 0 || rezero_chord ||
                          vr_lx != 128 || vr_ly != 128 || vr_rx != 128 || vr_ry != 128;
    return result;
}

inline bool AudioHapticsEnabled() {
    static const bool enabled = [] {
        if (const char* v = std::getenv("KYTY_VR_AUDIO_HAPTICS"); v != nullptr && v[0] == '1') {
            return true;
        }
        return false;
    }();
    return enabled;
}

inline std::uint8_t HapticMinMotor() {
    static const std::uint8_t threshold = [] {
        const char* v = std::getenv("KYTY_VR_HAPTICS_MIN");
        if (v == nullptr || v[0] == '\0') {
            return std::uint8_t{28};
        }
        const long parsed = std::strtol(v, nullptr, 10);
        return static_cast<std::uint8_t>(std::clamp(parsed, 0L, 255L));
    }();
    return threshold;
}

inline void ComputeHapticAmplitudes(std::uint8_t large_motor, std::uint8_t small_motor, float intensity_scale,
                                    float& out_left, float& out_right) {
    const std::uint8_t floor   = HapticMinMotor();
    const std::uint8_t f_large = large_motor >= floor ? large_motor : 0;
    const std::uint8_t f_small = small_motor >= floor ? small_motor : 0;
    const float        scale   = std::clamp(intensity_scale, 0.0f, 1.0f);
    const float        large   = (static_cast<float>(f_large) / 255.0f) * scale;
    const float        small   = (static_cast<float>(f_small) / 255.0f) * scale;
    out_left  = std::clamp(std::max(large, small * 0.65f), 0.0f, 1.0f);
    out_right = std::clamp(std::max(small, large * 0.65f), 0.0f, 1.0f);
}

} // namespace VideoOutVrGamepad

#endif
