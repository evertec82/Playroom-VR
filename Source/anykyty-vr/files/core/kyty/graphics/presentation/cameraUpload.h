#pragma once

#include "graphics/presentation/stereoFrame.h"

namespace Libs::Vr {

// CPU results only: every acquisition still reads authoritative guest bytes and obtains a
// fresh GPU upload. Never retain an upload offset across command buffers or stream wraps.
class CameraUploadMemo {
public:
	struct Result {
		CameraBlock camera;
		std::optional<StereoFrame> paired;
		size_t byte_size = 576;
		bool transformed = false;
		const void* upload_stream = nullptr;
		uint64_t upload_tick = UINT64_MAX;
		uint64_t upload_offset = 0;
	};
	Result& PrepareRaw(uint64_t frame, int eye, const void* source_ptr, size_t byte_size,
	                   const CameraMatrix& head, const VrFramePose& pose,
	                   const CameraMatrix& rotation, const CameraMatrix& previous,
	                   bool* cache_hit = nullptr) {
		const auto matches = [&](const Entry& entry) {
			return entry.used && entry.frame == frame && entry.eye == eye &&
			       entry.byte_size == byte_size &&
			       std::memcmp(entry.source.data(), source_ptr, byte_size) == 0 &&
			       Same(entry.head, head) && Same(entry.rotation, rotation) &&
			       Same(entry.previous, previous) &&
			       SamePose(entry.pose.head, pose.head) &&
			       SamePose(entry.pose.eyes[0], pose.eyes[0]) &&
			       SamePose(entry.pose.eyes[1], pose.eyes[1]) &&
			       entry.pose.fovs == pose.fovs;
		};
		if (matches(entries[last_hit])) {
			if (cache_hit) *cache_hit = true;
			return entries[last_hit].result;
		}
		for (size_t i = 0; i < entries.size(); ++i) {
			if (i == last_hit) continue;
			if (matches(entries[i])) {
				last_hit = i;
				if (cache_hit) *cache_hit = true;
				return entries[i].result;
			}
		}
		const size_t idx = next++ % entries.size();
		last_hit = idx;
		auto& entry = entries[idx];
		entry.used = true;
		entry.frame = frame;
		entry.eye = eye;
		entry.byte_size = byte_size;
		entry.source.fill(0.0f);
		std::memcpy(entry.source.data(), source_ptr, byte_size);
		entry.head = head;
		entry.pose = pose;
		entry.rotation = rotation;
		entry.previous = previous;
		entry.result.camera = entry.source;
		entry.result.byte_size = byte_size;
		entry.result.upload_stream = nullptr;
		entry.result.upload_tick = UINT64_MAX;
		entry.result.upload_offset = 0;
		entry.result.paired = PrepareStereoFrame(frame, entry.source, head, pose, camera_previous_head,
		                                          camera_previous_pose, HeadsetProjectionEnabled(), byte_size);
		if (entry.result.paired && entry.result.paired->headset_projection) {
			entry.result.camera = entry.result.paired->cameras[eye];
			entry.result.transformed = true;
		} else {
			entry.result.transformed = RotateCameraBlock(entry.result.camera, rotation, &previous,
			                                             nullptr, nullptr, byte_size);
		}
		++preparations;
		if (cache_hit) *cache_hit = false;
		return entry.result;
	}
	uint64_t Preparations() const { return preparations; }

private:
	template <typename T> static bool Same(const T& a, const T& b) {
		return std::memcmp(a.data(), b.data(), sizeof(a)) == 0;
	}
	static bool SamePose(const VrPose& a, const VrPose& b) {
		return a.valid == b.valid &&
		       std::memcmp(a.orientation, b.orientation, sizeof(a.orientation)) == 0 &&
		       std::memcmp(a.position, b.position, sizeof(a.position)) == 0;
	}
	struct Entry {
		bool used = false;
		uint64_t frame = 0;
		int eye = 0;
		size_t byte_size = 576;
		CameraBlock source;
		CameraMatrix head, rotation, previous;
		VrFramePose pose;
		Result result;
	};
	std::array<Entry, 8> entries;
	size_t next = 0;
	size_t last_hit = 0;
	uint64_t preparations = 0;
};

} // namespace Libs::Vr
