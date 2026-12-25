// Lustre: Wwise's search paths and packages by UTF-8 path. The integration turns text into bytes with the system's language setting, which
// for an app is plain ASCII: a folder with any other letter would not be found. Compiled with the integration's headers (build.py).
#include "stdafx.h"
#include <AK/SoundEngine/Common/AkTypes.h>
#include <AK/SoundEngine/Common/AkStreamMgrModule.h>
#include "AkFilePackageLowLevelIOBlocking.h"
extern CAkFilePackageLowLevelIOBlocking g_lowLevelIO;
extern "C" __attribute__((visibility("default"))) int lustre_add_base_path(const char *path) { return g_lowLevelIO.AddBasePath(path); }
extern "C" __attribute__((visibility("default"))) int lustre_load_package(const char *path, AkUInt32 *id) { return g_lowLevelIO.LoadFilePackage(path, *id); }
