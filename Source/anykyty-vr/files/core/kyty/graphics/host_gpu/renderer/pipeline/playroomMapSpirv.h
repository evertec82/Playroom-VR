#pragma once

#include <spirv/unified1/spirv.hpp>

#include <array>
#include <bit>
#include <cstddef>
#include <cstdint>
#include <limits>
#include <span>
#include <vector>

namespace Libs::Graphics {

inline std::vector<uint32_t> ScalePlayroomMapFragCoord(std::span<const uint32_t> spirv,
                                                       std::array<float, 2> coordinate_scale) {
	constexpr size_t header_size = 5;
	if (spirv.size() < header_size || spirv[0] != spv::MagicNumber || spirv[3] == 0 ||
	    spirv[3] > std::numeric_limits<uint32_t>::max() - 4 ||
	    !(coordinate_scale[0] > 0.0f && coordinate_scale[0] < 1.0f) ||
	    !(coordinate_scale[1] > 0.0f && coordinate_scale[1] < 1.0f)) {
		return {};
	}
	const auto opcode = [](uint32_t word) { return static_cast<spv::Op>(word & spv::OpCodeMask); };
	const auto encode = [](spv::Op op, uint32_t count) { return (count << spv::WordCountShift) | op; };
	std::vector<std::span<const uint32_t>> instructions;
	uint32_t frag_coord = 0;
	size_t first_function = 0;
	bool fragment_entry = false;
	for (size_t offset = header_size; offset < spirv.size();) {
		const auto count = spirv[offset] >> spv::WordCountShift;
		if (count == 0 || count > spirv.size() - offset) return {};
		const auto inst = spirv.subspan(offset, count);
		const auto op = opcode(inst[0]);
		if (op == spv::OpDecorate && count == 4 && inst[2] == spv::DecorationBuiltIn &&
		    inst[3] == spv::BuiltInFragCoord) {
			if (frag_coord != 0 || inst[1] == 0 || inst[1] >= spirv[3]) return {};
			frag_coord = inst[1];
		}
		if (op == spv::OpEntryPoint) {
			if (count < 4 || fragment_entry || inst[1] != spv::ExecutionModelFragment) return {};
			fragment_entry = true;
		}
		if (op == spv::OpFunction && first_function == 0) first_function = offset;
		instructions.push_back(inst);
		offset += count;
	}
	if (!fragment_entry || frag_coord == 0 || first_function == 0) return {};

	uint32_t vector_pointer = 0;
	uint32_t vector_type = 0;
	uint32_t float_type = 0;
	for (const auto inst: instructions) {
		if (opcode(inst[0]) == spv::OpVariable && inst.size() == 4 && inst[2] == frag_coord &&
		    inst[3] == spv::StorageClassInput) vector_pointer = inst[1];
	}
	for (const auto inst: instructions) {
		if (opcode(inst[0]) == spv::OpTypePointer && inst.size() == 4 && inst[1] == vector_pointer &&
		    inst[2] == spv::StorageClassInput) vector_type = inst[3];
	}
	for (const auto inst: instructions) {
		if (opcode(inst[0]) == spv::OpTypeVector && inst.size() == 4 && inst[1] == vector_type && inst[3] == 4) {
			float_type = inst[2];
		}
	}
	if (float_type == 0) return {};

	uint32_t scalar_pointer = 0;
	bool float32 = false;
	for (const auto inst: instructions) {
		if (opcode(inst[0]) == spv::OpTypePointer && inst.size() == 4 && inst[2] == spv::StorageClassInput &&
		    inst[3] == float_type) scalar_pointer = inst[1];
		if (opcode(inst[0]) == spv::OpTypeFloat && inst.size() == 3 && inst[1] == float_type && inst[2] == 32) {
			float32 = true;
		}
	}
	if (!float32 || scalar_pointer == 0) return {};

	std::array<uint32_t, 2> component_pointers {};
	for (const auto inst: instructions) {
		const auto op = opcode(inst[0]);
		if ((op != spv::OpAccessChain && op != spv::OpInBoundsAccessChain && op != spv::OpPtrAccessChain &&
		     op != spv::OpInBoundsPtrAccessChain) || inst.size() < 4 || inst[3] != frag_coord) continue;
		if (op != spv::OpAccessChain || inst.size() != 5 || inst[1] != scalar_pointer || inst[2] == 0) return {};
		bool found = false;
		for (const auto constant: instructions) {
			if (opcode(constant[0]) != spv::OpConstant || constant.size() != 4 || constant[2] != inst[4]) continue;
			const auto component = constant[3];
			if (component >= component_pointers.size() || component_pointers[component] != 0) return {};
			component_pointers[component] = inst[2];
			found = true;
			break;
		}
		if (!found) return {};
	}
	if (component_pointers[0] == 0 || component_pointers[1] == 0 || component_pointers[0] == component_pointers[1]) {
		return {};
	}

	std::array<size_t, 2> loads {};
	for (const auto inst: instructions) {
		if (opcode(inst[0]) != spv::OpLoad || inst.size() < 4) continue;
		if (inst[3] == frag_coord) return {};
		for (size_t axis = 0; axis < loads.size(); ++axis) {
			if (inst[3] != component_pointers[axis]) continue;
			if (inst.size() != 4 || inst[1] != float_type || inst[2] == 0 || inst[2] >= spirv[3] || loads[axis] != 0) {
				return {};
			}
			loads[axis] = static_cast<size_t>(inst.data() - spirv.data());
			if (loads[axis] <= first_function) return {};
		}
	}
	if (loads[0] == 0 || loads[1] == 0) return {};

	std::vector<uint32_t> result(spirv.begin(), spirv.begin() + header_size);
	result.reserve(spirv.size() + 18);
	const uint32_t scale_id = spirv[3];
	result[3] += 4;
	for (const auto inst: instructions) {
		const auto offset = static_cast<size_t>(inst.data() - spirv.data());
		if (offset == first_function) {
			result.insert(result.end(), {encode(spv::OpConstant, 4), float_type, scale_id,
			                             std::bit_cast<uint32_t>(coordinate_scale[0])});
			result.insert(result.end(), {encode(spv::OpConstant, 4), float_type, scale_id + 1,
			                             std::bit_cast<uint32_t>(coordinate_scale[1])});
		}
		if (offset == loads[0] || offset == loads[1]) {
			const uint32_t axis = offset == loads[0] ? 0 : 1;
			const uint32_t raw_id = scale_id + 2 + axis;
			result.insert(result.end(), {inst[0], float_type, raw_id, inst[3]});
			result.insert(result.end(), {encode(spv::OpFMul, 5), float_type, inst[2], raw_id, scale_id + axis});
		} else {
			result.insert(result.end(), inst.begin(), inst.end());
		}
	}
	return result;
}

}
