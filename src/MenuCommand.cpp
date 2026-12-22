// Explorer context menu entry. It only passes the selected files to OnlineFixExtract.exe,
// which sits in the same folder as this DLL.
#include <windows.h>
#include <shlobj_core.h>
#include <shlwapi.h>
#include <wrl/module.h>
#include <wrl/implements.h>
#include <string>

using namespace Microsoft::WRL;

static HMODULE g_module;

static std::wstring AppPath()
{
    wchar_t path[MAX_PATH] = {};
    GetModuleFileNameW(g_module, path, MAX_PATH);
    PathRemoveFileSpecW(path);
    return std::wstring(path) + L"\\OnlineFixExtract.exe";
}

class __declspec(uuid("7B2E6C51-9D4A-4F0E-B3A8-2C61E5F0A917")) MenuCommand
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand>
{
public:
    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* name) override { return SHStrDupW(L"Extract Online-Fix file", name); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override
    {
        wchar_t winrar[MAX_PATH] = {};
        DWORD size = sizeof(winrar);
        if (RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\WinRAR.exe",
                nullptr, RRF_RT_REG_SZ, nullptr, winrar, &size) != ERROR_SUCCESS)
        {
            *icon = nullptr;
            return E_NOTIMPL;
        }
        return SHStrDupW((std::wstring(winrar) + L",0").c_str(), icon);
    }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* id) override { *id = __uuidof(MenuCommand); return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override { *state = ECS_ENABLED; return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_DEFAULT; return S_OK; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override { *commands = nullptr; return E_NOTIMPL; }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        if (!items) return E_INVALIDARG;
        DWORD count = 0;
        HRESULT hr = items->GetCount(&count);
        if (FAILED(hr)) return hr;

        std::wstring app = AppPath();
        std::wstring command = L"\"" + app + L"\"";
        for (DWORD i = 0; i < count; i++)
        {
            ComPtr<IShellItem> item;
            PWSTR path = nullptr;
            if (SUCCEEDED(items->GetItemAt(i, &item)) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
            {
                command += L" \"" + std::wstring(path) + L"\"";
                CoTaskMemFree(path);
            }
        }
        if (command.size() >= 32767) return E_INVALIDARG;

        STARTUPINFOW si = { sizeof(si) };
        PROCESS_INFORMATION pi = {};
        AllowSetForegroundWindow(ASFW_ANY);
        if (!CreateProcessW(app.c_str(), &command[0], nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi))
            return HRESULT_FROM_WIN32(GetLastError());
        AllowSetForegroundWindow(pi.dwProcessId);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return S_OK;
    }
};

CoCreatableClass(MenuCommand)

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** object)
{
    return Module<InProc>::GetModule().GetClassObject(clsid, iid, object);
}

STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().GetObjectCount() == 0 ? S_OK : S_FALSE;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = module;
        DisableThreadLibraryCalls(module);
    }
    return TRUE;
}
