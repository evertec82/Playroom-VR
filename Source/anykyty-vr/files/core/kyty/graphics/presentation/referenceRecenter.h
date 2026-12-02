#pragma once

#include <algorithm>
#include <cstdint>
#include <vector>

namespace Libs::Vr {
// The runtime announces a new origin before poses start using it. Only tag a valid sample
// at or after that time; the camera must never reset against a pose from the old origin.
class ReferenceRecenter {
public:
	void Schedule(int64_t time) { pending.push_back(time); }
	uint64_t Publish(int64_t time, bool valid) {
		if (valid && std::erase_if(pending, [time](int64_t change) { return change <= time; })) {
			++generation;
		}
		return generation;
	}
private:
	std::vector<int64_t> pending;
	uint64_t generation = 0;
};
} // namespace Libs::Vr
