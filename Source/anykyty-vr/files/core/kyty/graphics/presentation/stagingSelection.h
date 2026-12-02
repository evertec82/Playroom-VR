#pragma once

#include <cstdint>
#include <cstddef>

namespace Libs::Vr {

// Caller holds the staging lock. A pending headset copy must retire before changing the held slot.
template<class Slot, std::size_t N>
int SelectSource(const Slot (&slots)[N], int held, uint64_t shown) {
	int ready = -1;
	int pending = -1;
	for (std::size_t i = 0; i < N; ++i) {
		const auto& slot = slots[i];
		if (slot.sequence <= shown) continue;
		if (slot.producer->IsFree(slot.tick)) {
			if (ready < 0 || slot.sequence > slots[ready].sequence) ready = static_cast<int>(i);
		} else if (pending < 0 || slot.sequence < slots[pending].sequence) {
			pending = static_cast<int>(i);
		}
	}
	if (ready >= 0) return ready;
	if (held >= 0 && slots[held].sequence > shown) return held;
	return pending;
}

template<class Slot, std::size_t N>
int SelectWriteSlot(const Slot (&slots)[N], int latest, int held) {
	static_assert(N >= 3);
	int oldest = -1;
	for (std::size_t i = 0; i < N; ++i) {
		const auto index = static_cast<int>(i);
		if (index == latest || index == held) continue;
		if (oldest < 0 || slots[i].sequence < slots[oldest].sequence) oldest = index;
	}
	return oldest;
}

} // namespace Libs::Vr
