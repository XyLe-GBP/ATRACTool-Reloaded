#pragma once
#include <Windows.h>
#include <filesystem>
#include <fstream>
#include <set>
#include <stdexcept>
#include <string>

namespace UpdateFiles {
namespace fs = std::filesystem;
constexpr auto ResourceManifest = L".updater-package-resources.txt";
struct PathLess {
    bool operator()(const std::wstring& a, const std::wstring& b) const {
        return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_LESS_THAN;
    }
};
using ResourcePaths = std::set<std::wstring, PathLess>;

inline void CheckPath(const fs::path& path) {
    // Check every existing ancestor too: a normal-looking leaf can be under a junction.
    for (auto current = fs::absolute(path).lexically_normal(); !current.empty();) {
        DWORD attributes = GetFileAttributesW(current.c_str());
        if (attributes == INVALID_FILE_ATTRIBUTES || (attributes & FILE_ATTRIBUTE_REPARSE_POINT))
            throw std::runtime_error("Linked or inaccessible update path.");
        auto parent = current.parent_path();
        if (parent == current) break;
        current = parent;
    }
}
inline fs::path Relative(const fs::path& path, const fs::path& root) {
    auto relative = path.lexically_relative(root);
    if (relative.empty() || relative.is_absolute() || relative.has_root_path())
        throw std::runtime_error("Invalid relative update path.");
    for (const auto& part : relative) {
        auto value = part.wstring();
        if (value.empty() || value == L"." || value == L".." || value.find_first_of(L":\r\n") != std::wstring::npos)
            throw std::runtime_error("Unsafe relative update path.");
    }
    return relative;
}
inline bool Contains(const fs::path& root, const fs::path& path) {
    auto a = fs::absolute(root).lexically_normal();
    auto b = fs::absolute(path).lexically_normal();
    auto i = a.begin(), j = b.begin();
    for (; i != a.end(); ++i, ++j)
        if (j == b.end() || CompareStringOrdinal(i->c_str(), -1, j->c_str(), -1, TRUE) != CSTR_EQUAL) return false;
    return true;
}
inline void ValidateSeparateTrees(const fs::path& source, const fs::path& destination) {
    CheckPath(source); CheckPath(destination);
    if (Contains(source, destination) || Contains(destination, source))
        throw std::runtime_error("Overlapping update directories.");
}
inline void ValidateTree(const fs::path& root) {
    CheckPath(root);
    if (!fs::is_directory(root)) throw std::runtime_error("Expected an update directory.");
    for (const auto& entry : fs::recursive_directory_iterator(root)) {
        CheckPath(entry.path()); // throws before iterator can descend into a linked directory
        Relative(entry.path(), root);
        if (!entry.is_directory() && !entry.is_regular_file())
            throw std::runtime_error("Unsupported update file type.");
    }
}
inline ResourcePaths ReadResourceManifest(const fs::path& application) {
    auto manifest = application / ResourceManifest;
    ResourcePaths paths;
    if (!fs::exists(manifest)) return paths; // Pre-manifest installs: keep unknown custom res conservatively.
    CheckPath(manifest);
    if (fs::file_size(manifest) > 4 * 1024 * 1024) throw std::runtime_error("Oversized package resource manifest.");
    std::ifstream stream(manifest, std::ios::binary);
    std::string line;
    if (!std::getline(stream, line) || line != "ATRACTool package resources v1")
        throw std::runtime_error("Invalid package resource manifest.");
    while (std::getline(stream, line)) {
        auto relative = Relative(fs::u8path(line), fs::path());
        if (CompareStringOrdinal(relative.begin()->c_str(), -1, L"ffmpeg", -1, TRUE) == CSTR_EQUAL)
            throw std::runtime_error("Downloaded FFmpeg cannot be package-owned.");
        paths.insert(relative.generic_wstring());
    }
    if (!stream.eof()) throw std::runtime_error("Could not read package resource manifest.");
    return paths;
}
} // namespace UpdateFiles

// The ZIP is extracted on the install volume. Record original package resources
// before adding user files, then publish the complete directory by renaming it.
inline void RecordPackageResources(const std::filesystem::path& source) {
    namespace fs = std::filesystem;
    using namespace UpdateFiles;
    if (fs::exists(source / ResourceManifest) || fs::exists(source / L"res" / L"ffmpeg"))
        throw std::runtime_error("Package contains reserved files.");
    std::string resourceList = "ATRACTool package resources v1\n";
    auto resources = source / L"res";
    for (const auto& entry : fs::recursive_directory_iterator(resources)) {
        CheckPath(entry.path());
        resourceList += Relative(entry.path(), resources).generic_u8string() + "\n";
        if (resourceList.size() > 4 * 1024 * 1024) throw std::runtime_error("Too many package resources.");
    }
    std::ofstream manifest(source / ResourceManifest, std::ios::binary);
    manifest << resourceList;
    manifest.close();
    if (!manifest) throw std::runtime_error("Could not write package resource manifest.");
}

// Called while the complete previous application is still available for rollback.
// New package files win. Preserve missing user resources, but not recorded old package assets.
// First migration has no ownership record, so unknown missing res files remain preserved.
inline void PreserveUserResources(const std::filesystem::path& previous, const std::filesystem::path& next) {
    namespace fs = std::filesystem;
    using namespace UpdateFiles;
    if (!fs::exists(previous)) return;
    ValidateSeparateTrees(previous, next);
    ValidateTree(previous); ValidateTree(next);
    auto packageResources = ReadResourceManifest(previous.parent_path());
    if (fs::exists(previous / L"ffmpeg") && fs::exists(next / L"ffmpeg"))
        throw std::runtime_error("Update package includes user-owned res/ffmpeg. Refusing to replace downloaded FFmpeg.");
    for (const auto& entry : fs::recursive_directory_iterator(previous)) {
        CheckPath(entry.path());
        auto relative = Relative(entry.path(), previous);
        if (packageResources.count(relative.generic_wstring())) continue;
        auto destination = next / relative;
        if (fs::exists(destination)) continue; // New package owns this path, including type changes.
        fs::create_directories(destination.parent_path());
        CheckPath(destination.parent_path());
        if (entry.is_directory()) fs::create_directory(destination);
        else fs::copy_file(entry.path(), destination, fs::copy_options::none);
    }
}

// Keep data saved beside the application without bringing back obsolete
// executables or libraries. Both trees have been validated before this pass.
inline void PreserveUserMedia(const std::filesystem::path& previous, const std::filesystem::path& next) {
    namespace fs = std::filesystem;
    using namespace UpdateFiles;
    static const ResourcePaths extensions{
        L".atplaylist", L".wav", L".flac", L".at3", L".at9", L".nus3bank", L".nub2",
        L".aea", L".oma", L".omg", L".kdr", L".dsf", L".dff", L".mp3", L".ogg",
        L".m4a", L".aac", L".aif", L".aiff", L".alac", L".opus", L".wma",
        L".png", L".jpg", L".jpeg", L".bmp", L".gif", L".log"
    };
    static const ResourcePaths excluded{ L"res", L"_temp", L"_tempAudio" };
    for (fs::recursive_directory_iterator it(previous), end; it != end; ++it) {
        if (it->is_directory()) {
            if (!it.depth() && excluded.count(it->path().filename().wstring()))
                it.disable_recursion_pending();
            continue;
        }
        if (!extensions.count(it->path().extension().wstring())) continue;
        const auto destination = next / Relative(it->path(), previous);
        if (fs::exists(destination))
            throw std::runtime_error("An update file conflicts with user media. Move the media outside the application folder first.");
        fs::create_directories(destination.parent_path());
        CheckPath(destination.parent_path());
        fs::copy_file(it->path(), destination, fs::copy_options::none);
    }
}
