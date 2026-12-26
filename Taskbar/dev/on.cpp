// Development only: on.exe <process id> <library> <settings file> <seconds>. Turns the look on, waits, ends.
#include "inject.h"
#include <cstdio>
#include <cstdlib>
int wmain(int n, wchar_t** a) {
  if (n < 5) return 2; wchar_t me[20], id[40]; swprintf(me, 20, L"%lu", GetCurrentProcessId()); WritePrivateProfileStringW(L"look", L"host", me, a[3]); GetPrivateProfileStringW(L"look", L"id", L"test", id, 40, a[3]);
  wchar_t e[90]; swprintf(e, 90, L"Local\\PillDock.Taskbar.%s.%s", id, a[1]); if (HANDLE h = OpenEventW(EVENT_MODIFY_STATE, FALSE, e)) { SetEvent(h); wprintf(L"told it\n"); }
  else { const GUID c = {0x5b0e6c51,0x6f0b,0x4c0b,{0x9c,0x44,0x6a,0x2f,0x5b,0x1d,0x7e,0x11}}; HRESULT hr = Inject(_wtoi(a[1]), a[2], c, a[3]); wprintf(L"%08lx\n", hr); if (FAILED(hr)) return 1; }
  fflush(stdout); Sleep(_wtoi(a[4]) * 1000); return 0;
}
