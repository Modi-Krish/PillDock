// Development only: read.exe <process id> <reader.dll> <file to write>
#include "inject.h"
#include <cstdio>
#include <cstdlib>
int wmain(int n, wchar_t** a) {
  if (n < 4) return 2; const GUID c = {0x5b0e6c51,0x6f0b,0x4c0b,{0x9c,0x44,0x6a,0x2f,0x5b,0x1d,0x7e,0x01}};
  HRESULT hr = Inject(_wtoi(a[1]), a[2], c, a[3]); wprintf(L"%08lx\n", hr); return FAILED(hr);
}
