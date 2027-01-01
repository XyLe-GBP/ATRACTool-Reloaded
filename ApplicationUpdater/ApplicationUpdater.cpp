#include "Common.h"
#include "PreserveResources.h"
#include <charconv>
#include <system_error>

namespace fs = std::filesystem;
namespace {
constexpr auto Executable = L"ATRACTool-Reloaded.exe";

bool Retryable(DWORD code) {
    return code == ERROR_SHARING_VIOLATION || code == ERROR_LOCK_VIOLATION || code == ERROR_ACCESS_DENIED;
}

template<class Action>
void Retry(const char* operation, Action action) {
    const auto deadline = GetTickCount64() + 30000;
    for (DWORD delay = 50;; delay = (std::min)(delay * 2, 500UL)) {
        if (action()) return;
        const auto error = GetLastError();
        if (!Retryable(error) || GetTickCount64() >= deadline)
            throw std::system_error(error, std::system_category(), operation);
        Sleep(delay);
    }
}

void WaitForApplication(const std::string& pidText) {
    if (pidText.empty()) return; // Legacy two-line updater.dat.
    DWORD pid = 0;
    const char* end = pidText.data() + pidText.size();
    auto parsed = std::from_chars(pidText.data(), end, pid);
    if (parsed.ec != std::errc{} || parsed.ptr != end || !pid || pid == GetCurrentProcessId())
        throw std::runtime_error("Invalid application process ID.");
    HANDLE process = OpenProcess(SYNCHRONIZE, FALSE, pid);
    if (!process) {
        if (GetLastError() == ERROR_INVALID_PARAMETER) return; // Already exited.
        throw std::runtime_error("Could not check whether the application has closed.");
    }
    DWORD result = WaitForSingleObject(process, 30000);
    CloseHandle(process);
    if (result != WAIT_OBJECT_0) throw std::runtime_error("The application is still running.");
}

void MoveTree(const fs::path& from, const fs::path& to) {
    Retry("Moving application directory", [&] { return MoveFileW(from.c_str(), to.c_str()); });
}

void Launch(const fs::path& app) {
    auto exe = app / Executable;
    STARTUPINFOW startup{};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process{};
    Retry("Starting the updated application", [&] {
        return CreateProcessW(exe.c_str(), nullptr, nullptr, nullptr, FALSE, 0,
            nullptr, app.c_str(), &startup, &process);
    });
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
}

void RemoveOwnedTree(const fs::path& path) noexcept {
    try {
        UpdateFiles::ValidateTree(path);
        fs::remove_all(path);
    } catch (const std::exception& e) {
        std::cerr << "Keeping update files: " << e.what() << '\n';
    }
}

void Install(const fs::path& workspace) {
    using namespace UpdateFiles;
    CheckPath(workspace);
    auto info = workspace / L"updater.dat";
    auto archive = workspace / L"atractool-rel.zip";
    CheckPath(info);
    CheckPath(archive);
    if (fs::file_size(info) > 65536 || !fs::is_regular_file(archive) || !fs::file_size(archive))
        throw std::runtime_error("Invalid update information or missing archive.");

    std::string location, type, pid;
    std::ifstream input(info);
    if (!std::getline(input, location) || !std::getline(input, type) ||
        (type != "release" && type != "portable") || location.find('\0') != std::string::npos)
        throw std::runtime_error("Invalid update information.");
    std::getline(input, pid);
    input.close();

    auto app = fs::u8path(location).lexically_normal();
    auto staging = workspace / L"updater-temp";
    auto backup = workspace / L"application.update-backup";
    auto package = staging / (type == "portable" ? L"release-portable" : L"release");
    if (!app.is_absolute() || app == app.root_path() || !fs::is_regular_file(app / Executable) ||
        Contains(app, workspace) || Contains(staging, app) || Contains(backup, app) ||
        (!pid.empty() && !fs::equivalent(workspace.parent_path(), app.parent_path())) ||
        (pid.empty() && !fs::equivalent(workspace, app.parent_path())))
        throw std::runtime_error("Unexpected application directory.");
    CheckPath(app);
    if (fs::exists(backup) || !fs::create_directory(staging))
        throw std::runtime_error("Previous update files exist. They have not been deleted.");

    std::cout << "Extracting package..." << std::endl;
    Common common;
    if (!common.ExtractZip(archive.c_str(), staging.c_str()))
        throw std::runtime_error("Could not extract the update.");
    ValidateSeparateTrees(package, app);
    ValidateTree(staging);
    if (!fs::is_regular_file(package / Executable) || !fs::file_size(package / Executable) ||
        !fs::is_directory(package / L"res") || fs::exists(package / L"updated.dat"))
        throw std::runtime_error("Incomplete update package.");
    RecordPackageResources(package);

    // Wait before reading user settings: the closing application can still save them.
    WaitForApplication(pid);
    ValidateTree(app);
    PreserveUserResources(app / L"res", package / L"res");
    PreserveUserMedia(app, package);
    for (auto name : { L"updater.exe", L"psp_at3tool.exe", L"ps3_at3tool.exe", L"psv_at9tool.exe", L"ps4_at9tool.exe" }) {
        const auto file = package / L"res" / name;
        if (!fs::is_regular_file(file) || !fs::file_size(file))
            throw std::runtime_error("A required application tool is missing.");
    }
    auto config = app / L"app.config";
    auto nextConfig = package / L"app.config";
    if ((fs::exists(config) && !fs::is_regular_file(config)) ||
        (fs::exists(nextConfig) && !fs::is_regular_file(nextConfig)))
        throw std::runtime_error("Expected a regular app.config file.");
    if (fs::exists(config))
        Retry("Preserving app.config", [&] { return CopyFileW(config.c_str(), nextConfig.c_str(), FALSE); });

    std::ofstream marker(package / L"updated.dat", std::ios::binary);
    marker << "updated.\n" << workspace.filename().u8string() << '\n' << GetCurrentProcessId() << '\n';
    marker.close();
    if (!marker) throw std::runtime_error("Could not write the update marker.");

    std::cout << "Installing verified files..." << std::endl;
    MoveTree(app, backup);
    bool published = false;
    try {
        MoveTree(package, app);
        published = true;
        Launch(app);
    } catch (...) {
        try {
            if (published) MoveTree(app, package);
            MoveTree(backup, app);
        } catch (...) {
            throw std::runtime_error("Could not restore the previous application. Recover application.update-backup in the update workspace.");
        }
        throw;
    }

    RemoveOwnedTree(backup);
    RemoveOwnedTree(staging);
    std::error_code ignored;
    fs::remove(archive, ignored);
    fs::remove(info, ignored);
}
}

int main() {
    try {
        std::wstring module(32768, L'\0');
        auto length = GetModuleFileNameW(nullptr, module.data(), static_cast<DWORD>(module.size()));
        if (!length || length >= module.size()) throw std::runtime_error("Unknown updater location.");
        module.resize(length);
        Install(fs::path(module).parent_path());
        return 0;
    } catch (const std::exception& e) {
        std::cerr << "Update failed: " << e.what() << std::endl;
        if (GetFileType(GetStdHandle(STD_ERROR_HANDLE)) != FILE_TYPE_PIPE)
            MessageBoxA(nullptr, e.what(), "ATRACTool update failed", MB_ICONWARNING);
        return 1;
    }
}
