#include <windows.h>
#include "sdk/ipc/everything_ipc.h"

// Only the Yijing instance is addressable through this SDK build.
#undef EVERYTHING_IPC_WNDCLASS
#define EVERYTHING_IPC_WNDCLASS L"EVERYTHING_TASKBAR_NOTIFICATION_(Yijing)"
#include "sdk/src/Everything.c"
