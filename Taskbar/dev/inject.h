// Asks Windows to load a library into a program that draws with XAML, the way Visual Studio does to inspect one.
#pragma once
#include <windows.h>
#include <cwchar>
inline HRESULT Inject(DWORD pid, const wchar_t* dll, const GUID& clsid, const wchar_t* data) {
  typedef HRESULT(WINAPI * Init)(PCWSTR, DWORD, PCWSTR, PCWSTR, CLSID, PCWSTR);
  struct Job { DWORD pid; const wchar_t *dll, *data; GUID clsid; HRESULT hr; } j{pid, dll, data, clsid, E_FAIL};
  // One thread can only do this once, so every try gets a fresh one.
  HANDLE t = CreateThread(nullptr, 0, [](void* p) -> DWORD {
    auto& j = *(Job*)p; auto x = LoadLibraryExW(L"Windows.UI.Xaml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32); auto init = x ? (Init)(void*)GetProcAddress(x, "InitializeXamlDiagnosticsEx") : nullptr;
    if (!init) { j.hr = E_NOTIMPL; return 0; }
    for (int i = 1; i < 200; i++) { wchar_t name[40]; swprintf(name, 40, L"VisualDiagConnection%d", i); j.hr = init(name, j.pid, nullptr, j.dll, j.clsid, j.data); if (j.hr != HRESULT_FROM_WIN32(ERROR_NOT_FOUND)) break; }
    return 0; }, &j, 0, nullptr);
  WaitForSingleObject(t, 30000); CloseHandle(t); return j.hr;
}
