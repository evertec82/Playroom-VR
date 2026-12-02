// zarextract: copy chosen entries out of a ZArchive (.zar) without unpacking the whole archive.
// PlayroomNative uses it to read eboot.bin, sce_module/ and sce_sys/ from a dump packed as .zar; the game data stays in
// the archive, which AnyKyty reads directly as app0.zar. Built by Tools/build_anykyty.ps1 against AnyKyty's own
// ZArchive (MIT-0) and zstd (BSD) libraries. License of this file: GPL-2.0-only (see LICENSE).
//
//   zarextract extract <archive.zar> <out dir> <path>...    files or whole directories (archive paths, '/' separated)
//   zarextract rootfiles <archive.zar> <out dir> <max bytes> the files at the top of the archive smaller than <max bytes>
//   zarextract list <archive.zar> [<dir>]                    the entries of a directory (default: the top)
// Lines printed: "extracted <path> <bytes>", "missing <path>", or "error: ...". Exit codes: 0 done, 1 an entry was
// missing, 2 the archive cannot be read or a file cannot be written.
#include <zarchive/zarchivereader.h>

#include <cstdint>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string>
#include <vector>

namespace {

bool SafeRelative(const std::string& path) {
    if (path.empty() || path.front() == '/' || path.find(':') != std::string::npos || path.find('\\') != std::string::npos) return false;
    for (const auto& part : std::filesystem::path(path)) if (part == "..") return false;
    return true;
}

bool WriteFile(ZArchiveReader& reader, ZArchiveNodeHandle node, const std::string& path, const std::filesystem::path& outDir) {
    const auto target = outDir / std::filesystem::path(path);
    std::error_code error;
    std::filesystem::create_directories(target.parent_path(), error);
    std::ofstream out(target, std::ios::binary | std::ios::trunc);
    if (!out) { std::printf("error: cannot write %s\n", target.string().c_str()); return false; }
    const uint64_t size = reader.GetFileSize(node);
    std::vector<char> buffer(4u << 20);
    for (uint64_t offset = 0; offset < size;) {
        const uint64_t want = std::min<uint64_t>(buffer.size(), size - offset);
        const uint64_t got = reader.ReadFromFile(node, offset, want, buffer.data());
        if (got != want) { std::printf("error: %s is damaged in the archive\n", path.c_str()); return false; }
        out.write(buffer.data(), static_cast<std::streamsize>(got));
        offset += got;
    }
    if (!out) { std::printf("error: cannot write %s\n", target.string().c_str()); return false; }
    std::printf("extracted %s %llu\n", path.c_str(), static_cast<unsigned long long>(size));
    return true;
}

bool WriteTree(ZArchiveReader& reader, ZArchiveNodeHandle node, const std::string& path, const std::filesystem::path& outDir) {
    if (reader.IsFile(node)) return WriteFile(reader, node, path, outDir);
    std::error_code error;
    std::filesystem::create_directories(outDir / std::filesystem::path(path), error);
    const uint32_t count = reader.GetDirEntryCount(node);
    for (uint32_t index = 0; index < count; ++index) {
        ZArchiveReader::DirEntry entry;
        if (!reader.GetDirEntry(node, index, entry)) { std::printf("error: %s is damaged in the archive\n", path.c_str()); return false; }
        const std::string child = path + "/" + std::string(entry.name);
        const ZArchiveNodeHandle childNode = reader.LookUp(child);
        if (childNode == ZARCHIVE_INVALID_NODE || !WriteTree(reader, childNode, child, outDir)) return false;
    }
    return true;
}

}  // namespace

int main(int argc, char** argv) {
    if (argc < 3) {
        std::printf("usage: zarextract extract <archive.zar> <out dir> <path>... | rootfiles <archive.zar> <out dir> <max bytes> | list <archive.zar> [<dir>]\n");
        return 2;
    }
    const std::string command = argv[1];
    std::unique_ptr<ZArchiveReader> reader(ZArchiveReader::OpenFromFile(std::filesystem::path(argv[2])));
    if (!reader) { std::printf("error: %s is not a readable ZArchive\n", argv[2]); return 2; }

    if (command == "list") {
        const std::string dir = argc > 3 ? argv[3] : "";
        const ZArchiveNodeHandle node = reader->LookUp(dir, false, true);
        if (node == ZARCHIVE_INVALID_NODE) { std::printf("missing %s\n", dir.c_str()); return 1; }
        const uint32_t count = reader->GetDirEntryCount(node);
        for (uint32_t index = 0; index < count; ++index) {
            ZArchiveReader::DirEntry entry;
            if (!reader->GetDirEntry(node, index, entry)) return 2;
            std::printf("%s %s %llu\n", entry.isDirectory ? "dir" : "file", std::string(entry.name).c_str(),
                static_cast<unsigned long long>(entry.isFile ? entry.size : 0));
        }
        return 0;
    }
    if (argc < 4) return 2;
    const std::filesystem::path outDir = std::filesystem::path(argv[3]);
    if (command == "rootfiles") {
        if (argc < 5) return 2;
        const uint64_t limit = std::stoull(argv[4]);
        const ZArchiveNodeHandle root = reader->LookUp("", false, true);
        const uint32_t count = reader->GetDirEntryCount(root);
        for (uint32_t index = 0; index < count; ++index) {
            ZArchiveReader::DirEntry entry;
            if (!reader->GetDirEntry(root, index, entry)) return 2;
            const std::string name(entry.name);
            if (!entry.isFile || entry.size >= limit || !SafeRelative(name)) continue;
            const ZArchiveNodeHandle node = reader->LookUp(name, true, false);
            if (node == ZARCHIVE_INVALID_NODE || !WriteFile(*reader, node, name, outDir)) return 2;
        }
        return 0;
    }
    if (command != "extract") { std::printf("error: unknown command %s\n", command.c_str()); return 2; }
    int status = 0;
    for (int index = 4; index < argc; ++index) {
        const std::string path = argv[index];
        if (!SafeRelative(path)) { std::printf("error: refused path %s\n", path.c_str()); return 2; }
        const ZArchiveNodeHandle node = reader->LookUp(path);
        if (node == ZARCHIVE_INVALID_NODE) { std::printf("missing %s\n", path.c_str()); status = 1; continue; }
        if (!WriteTree(*reader, node, path, outDir)) return 2;
    }
    return status;
}
