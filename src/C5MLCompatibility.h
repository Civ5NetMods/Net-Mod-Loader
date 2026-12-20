#pragma once
// Optional export on signed managed modules (cdecl, no parameters).
// Called synchronously on the owner thread. No allocation, I/O or Lua calls
// are required. No report is preferable to guessing about an untested feature.
enum {
    C5ML_COMPAT_UNKNOWN=0,
    C5ML_COMPAT_OK=1,
    C5ML_COMPAT_PARTIAL=2,
    C5ML_COMPAT_NONE=3
};
typedef unsigned (__cdecl *C5MLCompatibilityFn)(void);
