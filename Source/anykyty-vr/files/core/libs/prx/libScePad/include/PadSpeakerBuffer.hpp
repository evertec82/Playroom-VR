#ifndef CORE_LIBS_PRX_LIBSCEPAD_PADSPEAKERBUFFER_HPP
#define CORE_LIBS_PRX_LIBSCEPAD_PADSPEAKERBUFFER_HPP

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>

class PadSpeakerBuffer {
public:
    static constexpr std::size_t MaxFrames = 3072;

    void Push(const float* left, const float* right, std::size_t stride, std::size_t count) {
        const auto retained = std::min(count, MaxFrames);
        const auto dropped = size + retained > MaxFrames ? size + retained - MaxFrames : 0;
        head = (head + dropped) % MaxFrames;
        size -= dropped;
        for (std::size_t frame = 0; frame < retained; ++frame) {
            const auto input = (count - retained + frame) * stride;
            const float mono = 0.5f * Finite(left[input]) + 0.5f * Finite(right[input]);
            samples[(head + size + frame) % MaxFrames] = std::clamp(mono, -1.0f, 1.0f);
        }
        size += retained;
    }

    std::size_t Take(float* mono, std::size_t count) {
        count = std::min(count, size);
        for (std::size_t frame = 0; frame < count; ++frame) {
            mono[frame] = samples[(head + frame) % MaxFrames];
        }
        head = (head + count) % MaxFrames;
        size -= count;
        return count;
    }

    void Clear() {
        head = 0;
        size = 0;
    }

    std::size_t Frames() const { return size; }

private:
    static float Finite(float sample) { return std::isfinite(sample) ? sample : 0.0f; }

    std::array<float, MaxFrames> samples{};
    std::size_t head = 0;
    std::size_t size = 0;
};

#endif
