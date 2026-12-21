#define WIN32_LEAN_AND_MEAN
#define DIRECTINPUT_VERSION 0x0800
#include <windows.h>
#include <dinput.h>

#include <filesystem>
#include <fstream>
#include <iterator>
#include <stdexcept>
#include <tuple>

namespace {
HMODULE system_dinput() {
    static const HMODULE real = []() -> HMODULE {
        wchar_t system[MAX_PATH]{};
        const auto length = GetSystemDirectoryW(system, static_cast<UINT>(std::size(system)));
        if (!length || length >= std::size(system)) return nullptr;
        const auto original = std::filesystem::path(system) / L"dinput8.dll";
        return LoadLibraryExW(original.c_str(), nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    }();
    return real;
}

template<class T>
T system_export(const char* name) {
    const auto real = system_dinput();
    return real ? reinterpret_cast<T>(GetProcAddress(real, name)) : nullptr;
}

template<class T>
T host_export(HMODULE module, const char* name) {
    const auto function = reinterpret_cast<T>(GetProcAddress(module, name));
    if (!function) throw std::runtime_error(name);
    return function;
}

// The newest 9.x hostfxr.dll below <dotnet root>\host\fxr, or an empty path when there is none.
std::filesystem::path newest_hostfxr(const std::filesystem::path& dotnet_root) {
    std::tuple<unsigned long, unsigned long> newest{};
    std::filesystem::path selected;
    std::error_code missing;
    for (const auto& entry : std::filesystem::directory_iterator(dotnet_root / L"host" / L"fxr", missing)) {
        const auto name = entry.path().filename().wstring();
        if (!entry.is_directory() || name.compare(0, 2, L"9.") != 0) continue;
        wchar_t* end{};
        const auto minor = std::wcstoul(name.c_str() + 2, &end, 10);
        if (*end != L'.' || end == name.c_str() + 2) continue;
        const auto* patch_start = end + 1;
        const auto patch = std::wcstoul(patch_start, &end, 10);
        if (end == patch_start || *end) continue;
        const auto candidate = entry.path() / L"hostfxr.dll";
        const auto version = std::tuple{minor, patch};
        if ((selected.empty() || version > newest) && std::filesystem::is_regular_file(candidate)) {
            selected = candidate;
            newest = version;
        }
    }
    return selected;
}

std::filesystem::path hostfxr_path(const std::filesystem::path& root) {
    // The Linux (Proton) package carries Microsoft's x86 runtime in Reloaded-II\Runtime\x86:
    // a game prefix has no 32-bit .NET, and the mod manager installs only x64 runtimes.
    // hostfxr takes the runtime root from its own location, so nothing machine-wide changes.
    // The Windows packages have no such folder and keep using Program Files (x86) below.
    if (auto bundled = newest_hostfxr(root / L"Runtime" / L"x86"); !bundled.empty())
        return bundled;

    // The x86 desktop runtime used by Blind Soldier. Keep the selection
    // local to this process and leave the machine's Reloaded settings alone.
    wchar_t program_files[MAX_PATH]{};
    const auto size = GetEnvironmentVariableW(L"ProgramFiles(x86)", program_files, static_cast<DWORD>(std::size(program_files)));
    if (!size || size >= std::size(program_files))
        throw std::runtime_error("The 32-bit Program Files directory is unavailable.");
    const auto selected = newest_hostfxr(std::filesystem::path(program_files) / L"dotnet");
    if (selected.empty()) throw std::runtime_error("The 32-bit .NET 9 runtime was not found in Reloaded-II\\Runtime\\x86 or Program Files (x86).");
    return selected;
}

int start_portable_host(const std::filesystem::path& root) {
    const auto module = LoadLibraryExW(hostfxr_path(root).c_str(), nullptr,
        LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!module) throw std::runtime_error("Could not load the 32-bit .NET 9 host.");
    using Initialize = int (__cdecl*)(const wchar_t*, const void*, void**);
    using Delegate = int (__cdecl*)(void*, int, void**);
    using Close = int (__cdecl*)(void*);
    using LoadAssembly = int (__stdcall*)(const wchar_t*, const wchar_t*, const wchar_t*,
        const wchar_t*, void*, void**);
    using StartFieldHost = int (__stdcall*)(const wchar_t*);
    const auto initialize = host_export<Initialize>(module, "hostfxr_initialize_for_runtime_config");
    const auto get_delegate = host_export<Delegate>(module, "hostfxr_get_runtime_delegate");
    const auto close = host_export<Close>(module, "hostfxr_close");
    const auto loader = root / L"Loader" / L"X86";
    const auto config = loader / L"Reloaded.Mod.Loader.runtimeconfig.json";
    void* handle{};
    if (initialize(config.c_str(), nullptr, &handle) < 0 || !handle)
        throw std::runtime_error("Could not initialize the Reloaded II runtime.");
    LoadAssembly load{};
    const int status = get_delegate(handle, 5, reinterpret_cast<void**>(&load));
    close(handle);
    if (status < 0 || !load) throw std::runtime_error("Could not initialize the Reloaded II assembly host.");

    StartFieldHost start{};
    const auto assembly = loader / L"Ff8.FieldHost.dll";
    const auto unmanaged = reinterpret_cast<const wchar_t*>(static_cast<INT_PTR>(-1));
    if (load(assembly.c_str(), L"Ff8.FieldHost.Entry, Ff8.FieldHost", L"Start", unmanaged,
        nullptr, reinterpret_cast<void**>(&start)) < 0 || !start)
        throw std::runtime_error("Could not start the FFVIII Reloaded II host.");
    return start(root.c_str());
}

DWORD WINAPI start_reloaded(void*) {
    std::filesystem::path root;
    try {
        wchar_t executable[32768]{};
        const auto length = GetModuleFileNameW(nullptr, executable, static_cast<DWORD>(std::size(executable)));
        if (!length || length == std::size(executable))
            return 1;

        const std::filesystem::path path(executable);
        if (_wcsicmp(path.filename().c_str(), L"FFVIII.exe") != 0)
            return 0;

        // Use the same game-local Reloaded layout as Blind Soldier. The loader
        // consumes its own Apps and Mods directories from this portable root.
        root = path.parent_path() / L"Reloaded-II";
        if (!std::filesystem::is_regular_file(root / L"portable.txt"))
            return 0;
        return static_cast<DWORD>(start_portable_host(root));
    } catch (const std::exception& error) {
        if (!root.empty())
            std::ofstream(root / L"ff8-bootstrap.log", std::ios::app) << error.what() << '\n';
        return 1;
    }
}
}

extern "C" HRESULT WINAPI ff8_DirectInput8Create(HINSTANCE instance, DWORD version, REFIID iid,
                                               LPVOID* output, LPUNKNOWN outer) {
    const auto forward = system_export<decltype(&ff8_DirectInput8Create)>("DirectInput8Create");
    return forward ? forward(instance, version, iid, output, outer) : E_FAIL;
}

extern "C" HRESULT WINAPI ff8_DllCanUnloadNow() {
    const auto forward = system_export<decltype(&ff8_DllCanUnloadNow)>("DllCanUnloadNow");
    return forward ? forward() : S_FALSE;
}

extern "C" HRESULT WINAPI ff8_DllGetClassObject(REFCLSID clsid, REFIID iid, LPVOID* output) {
    const auto forward = system_export<decltype(&ff8_DllGetClassObject)>("DllGetClassObject");
    return forward ? forward(clsid, iid, output) : CLASS_E_CLASSNOTAVAILABLE;
}

extern "C" HRESULT WINAPI ff8_DllRegisterServer() {
    const auto forward = system_export<decltype(&ff8_DllRegisterServer)>("DllRegisterServer");
    return forward ? forward() : E_FAIL;
}

extern "C" HRESULT WINAPI ff8_DllUnregisterServer() {
    const auto forward = system_export<decltype(&ff8_DllUnregisterServer)>("DllUnregisterServer");
    return forward ? forward() : E_FAIL;
}

extern "C" LPCDIDATAFORMAT WINAPI ff8_GetdfDIJoystick() {
    const auto forward = system_export<decltype(&ff8_GetdfDIJoystick)>("GetdfDIJoystick");
    return forward ? forward() : nullptr;
}

BOOL WINAPI DllMain(HINSTANCE module, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(module);
        // The worker starts after DLL initialization has released the loader lock.
        const auto worker = CreateThread(nullptr, 0, start_reloaded, nullptr, 0, nullptr);
        if (worker) CloseHandle(worker);
    }
    return TRUE;
}

