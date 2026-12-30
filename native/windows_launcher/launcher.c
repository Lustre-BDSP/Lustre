// our Lustre.exe for Windows: Unity's own player executable does nothing but call UnityMain2 in UnityPlayer.dll (Unity ships
// its source with the editor, WindowsStandaloneSupport/Source/WindowsPlayer). This one does the same, after moving the files Unity
// would otherwise keep in the user's profile into the game folder (docs/PLAYER_PACKAGING.md, "Where things are stored"):
//   - TEMP and TMP point at cache\: Unity's temporary cache (the Vulkan pipeline cache vulkan_pso_cache.bin) and the crash
//     handler's reports (Crashes\) go there instead of %TEMP%\<company>\<product>;
//   - -logFile logs\Lustre.log is added unless the command line has a -logFile already: Unity's log instead of
//     %USERPROFILE%\AppData\LocalLow\<company>\<product>\Player.log;
//   - Unity's engine prefs (PlayerPrefs: the game's own values, and the window's size and mode; in the registry under
//     HKEY_CURRENT_USER\Software\<company>\<product>, and Software\unknown\unknown, which this Unity uses on Linux) are kept in
//     settings.ini (engine_prefs_windows=, base64) between runs: put into the registry before the player starts, taken back after it ends, and the
//     keys removed (see PutPrefsInPlace and Finish: a second copy of the game from the same Lustre folder joins the first, one from
//     another one is refused while it runs); the empty LocalLow\<company>\<product> folder Unity makes at start goes
//     too. A player that ends itself at once (PcArgs.Exit: headless runs, the first start's restart) ends this process too: it
//     calls the exported LustreLauncherAfterRun first. A game this executable is started from again waits for it (WaitForTheEarlierGame).
//     The player can also end this process inside UnityMain2 without either: Unity's "Failed to initialize player" (no Vulkan
//     GPU or driver) ends it with exit() or ExitProcess. So a second copy of this executable, started with --lustre-after-run,
//     waits for the game process to end however it ends (killed too) and does the same clean-up from outside (StartAfterRunWatch).
// They lie in the Lustre folder: the one BDSP_USER_DIR names, else --user-dir <folder>, else RECOMPLAUNCHER_DATA, else this executable's own, or the one
// above it when that is called program - as PcPaths decides it. A release with a program\ folder has this executable twice: the one
// in the Lustre folder only starts the one in program\, beside which Unity's files lie, and waits for it (StartInProgram).
// (flags spelt as PcArgs reads them: any number of dashes, any case, `=value`). When that folder cannot be made or written,
// nothing is moved and the log goes nowhere (-logFile -): the player then shows why it cannot start (PcPaths.Problem).
// LUSTRE_COMPANY / LUSTRE_PRODUCT: the PlayerSettings names, given by build.sh.
#define WIN32_LEAN_AND_MEAN
#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <initguid.h>
#include <knownfolders.h>
#include <wchar.h>
#include <stdio.h>
#include <stdlib.h>

#ifndef LUSTRE_COMPANY
#define LUSTRE_COMPANY L"Lustre"
#endif
#ifndef LUSTRE_PRODUCT
#define LUSTRE_PRODUCT L"Lustre"
#endif

// as Unity's executable: hints that the discrete GPU should run the game on Optimus / Enduro laptops, and the Direct3D 12 Agility
// SDK the player ships in D3D12\. These are the values Unity's executable of this editor version exports: they change with Unity,
// and setup/stages/product.py stops the build when they are not those of the executable Unity just built
__declspec(dllexport) DWORD NvOptimusEnablement = 0x00000001;
__declspec(dllexport) int AmdPowerXpressRequestHighPerformance = 1;
__declspec(dllexport) const UINT D3D12SDKVersion = 620;
__declspec(dllexport) const char *D3D12SDKPath = ".\\D3D12\\";

typedef int (*UnityMain2Fn)(HINSTANCE, LPCWSTR, LPWSTR, int);

static int Tells(void);

// Why the game does not start: in a window. A run that shows none (Tells) says it where its other lines go, and ends: nobody may be
// there to close a window.
static void Tell(const wchar_t *text)
{
    if (!Tells()) { MessageBoxW(NULL, text, L"Lustre", MB_ICONERROR | MB_OK); return; }
    HANDLE out = GetStdHandle(STD_OUTPUT_HANDLE);
    DWORD kind = out && out != INVALID_HANDLE_VALUE ? GetFileType(out) : FILE_TYPE_UNKNOWN, done;
    if (kind == FILE_TYPE_DISK || kind == FILE_TYPE_PIPE)
    {
        char bytes[4096];
        int n = WideCharToMultiByte(CP_UTF8, 0, text, -1, bytes, sizeof bytes, NULL, NULL);
        if (n > 0) { bytes[n - 1] = '\n'; WriteFile(out, bytes, (DWORD)n, &done, NULL); }
        return;
    }
    AttachConsole(ATTACH_PARENT_PROCESS);
    HANDLE console = CreateFileW(L"CONOUT$", GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    if (console == INVALID_HANDLE_VALUE) return;
    WriteConsoleW(console, text, (DWORD)wcslen(text), &done, NULL);
    WriteConsoleW(console, L"\r\n", 2, &done, NULL);
    CloseHandle(console);
}

static void Fail(const wchar_t *what, DWORD error)
{
    wchar_t text[600];
    _snwprintf(text, 600, L"Lustre could not start: %ls (Windows error %lu).", what, (unsigned long)error);
    text[599] = 0;
    Tell(text);
}

// ---- Unity's engine prefs (PlayerPrefs: the game's own values, and the window's size and mode, which Unity reads at start and
// writes when it quits) live in the registry while the game runs, and in settings.ini (engine_prefs_windows=) between runs: put
// into the registry before the player starts; after it ends the copy Unity wrote last is taken back and the keys go. Unity
// writes them under the player's names, HKEY_CURRENT_USER\Software\<company>\<product>; on Linux this Unity reads and writes
// unknown/unknown instead, so that key is handled too. A key another program had there is set aside beside the state (below)
// and put back after the run; a run whose clean-up never ran is finished at the next start. When the Lustre folder cannot be written there
// is nowhere to keep them: the run's own keys go, nothing else.
#define PREF_KEYS 2
static const wchar_t *const prefKeys[PREF_KEYS] = { L"Software\\" LUSTRE_COMPANY L"\\" LUSTRE_PRODUCT, L"Software\\unknown\\unknown" };
static const wchar_t *const prefParents[PREF_KEYS] = { L"Software\\" LUSTRE_COMPANY, L"Software\\unknown" };
static wchar_t userDir[32768];
static int keepPrefs;                       // the Lustre folder can be written
static volatile LONG afterRunDone;

typedef struct { BYTE *data; DWORD length, capacity; } Buffer;

static int Put(Buffer *b, const void *p, DWORD n)
{
    if (b->length + n > b->capacity)
    {
        DWORD c = b->capacity ? b->capacity : 4096;
        while (c < b->length + n) c *= 2;
        BYTE *d = b->data ? (BYTE *)HeapReAlloc(GetProcessHeap(), 0, b->data, c) : (BYTE *)HeapAlloc(GetProcessHeap(), 0, c);
        if (!d) return 0;
        b->data = d;
        b->capacity = c;
    }
    if (n) memcpy(b->data + b->length, p, n);
    b->length += n;
    return 1;
}

static void Release(Buffer *b)
{
    if (b->data) HeapFree(GetProcessHeap(), 0, b->data);
    b->data = NULL;
    b->length = b->capacity = 0;
}

// a key's values as bytes - "LPRF", format 1, then for each value: type, name length (characters), name, data length, data -
// with when it was written last and how many subkeys it has (Serialize keeps none). 0: no such key, or it could not be read
// whole; a key with no values is 1 (8 bytes).
static int Serialize(const wchar_t *key, Buffer *out, FILETIME *written, DWORD *subkeys)
{
    HKEY k;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, key, 0, KEY_READ, &k) != ERROR_SUCCESS) return 0;
    DWORD count = 0, maxName = 0, maxData = 0, sub = 0, format = 1;
    FILETIME t = { 0, 0 };
    int ok = RegQueryInfoKeyW(k, NULL, NULL, NULL, &sub, NULL, NULL, &count, &maxName, &maxData, NULL, &t) == ERROR_SUCCESS;
    wchar_t *name = ok ? (wchar_t *)HeapAlloc(GetProcessHeap(), 0, (maxName + 1) * sizeof(wchar_t)) : NULL;
    BYTE *data = ok ? (BYTE *)HeapAlloc(GetProcessHeap(), 0, maxData + 1) : NULL;
    ok = ok && name && data && Put(out, "LPRF", 4) && Put(out, &format, 4);
    for (DWORD i = 0; ok && i < count; i++)
    {
        DWORD nameLength = maxName + 1, dataLength = maxData + 1, type = 0;
        ok = RegEnumValueW(k, i, name, &nameLength, NULL, &type, data, &dataLength) == ERROR_SUCCESS &&
             Put(out, &type, 4) && Put(out, &nameLength, 4) && Put(out, name, nameLength * (DWORD)sizeof(wchar_t)) &&
             Put(out, &dataLength, 4) && Put(out, data, dataLength);
    }
    if (name) HeapFree(GetProcessHeap(), 0, name);
    if (data) HeapFree(GetProcessHeap(), 0, data);
    RegCloseKey(k);
    if (written) *written = t;
    if (subkeys) *subkeys = sub;
    if (!ok) Release(out);
    return ok;
}

// writes a Serialize'd copy into the key (made when missing): 0 unless every value was written
static int Restore(const Buffer *b, const wchar_t *key)
{
    if (b->length < 8 || memcmp(b->data, "LPRF", 4) != 0) return 0;
    HKEY k;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, key, 0, NULL, 0, KEY_SET_VALUE, NULL, &k, NULL) != ERROR_SUCCESS) return 0;
    static wchar_t name[16384];
    DWORD p = 8;
    int ok = 1;
    while (ok && b->length - p >= 8)
    {
        DWORD type, nameLength, dataLength;
        memcpy(&type, b->data + p, 4);
        memcpy(&nameLength, b->data + p + 4, 4);
        p += 8;
        ok = nameLength <= 16383 && (b->length - p) / 2 >= nameLength && b->length - p - nameLength * 2 >= 4;
        if (!ok) break;
        memcpy(name, b->data + p, nameLength * 2);
        name[nameLength] = 0;
        p += nameLength * 2;
        memcpy(&dataLength, b->data + p, 4);
        p += 4;
        ok = dataLength <= b->length - p && RegSetValueExW(k, name, 0, type, b->data + p, dataLength) == ERROR_SUCCESS;
        p += dataLength;
    }
    RegCloseKey(k);
    return ok && p == b->length;
}

static int ReadWhole(const wchar_t *path, Buffer *b);
static int WriteWhole(const wchar_t *path, const Buffer *b);

// ---- the kept copy: one line of settings.ini, base64; every other line stays as it is, byte for byte
#define KEPT_LINE "engine_prefs_windows="
static const char base64[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

static DWORD LineEnd(const Buffer *b, DWORD p)                             // (after its line feed)
{
    while (p < b->length && b->data[p] != '\n') p++;
    return p < b->length ? p + 1 : p;
}

static int IsKeptLine(const Buffer *b, DWORD p, DWORD end)
{
    return end - p > sizeof KEPT_LINE - 1 && memcmp(b->data + p, KEPT_LINE, sizeof KEPT_LINE - 1) == 0;
}

// 0: nothing is kept there
static int ReadKept(const wchar_t *settings, Buffer *out)
{
    Buffer all = { 0 };
    int ok = 0;
    if (!ReadWhole(settings, &all)) return 0;
    for (DWORD p = 0, end; p < all.length && !ok; p = end)
    {
        end = LineEnd(&all, p);
        if (!IsKeptLine(&all, p, end)) continue;
        DWORD bits = 0, n = 0;
        ok = 1;
        for (DWORD i = p + sizeof KEPT_LINE - 1; ok && i < end; i++)
        {
            const char *at = all.data[i] ? strchr(base64, all.data[i]) : NULL;
            if (!at) { if (all.data[i] == '=' || all.data[i] == '\r' || all.data[i] == '\n') break; ok = 0; break; }
            bits = bits << 6 | (DWORD)(at - base64);
            if (++n % 4 == 0) { BYTE t[3] = { (BYTE)(bits >> 16), (BYTE)(bits >> 8), (BYTE)bits }; ok = Put(out, t, 3); }
        }
        if (ok && n % 4 == 2) { BYTE t = (BYTE)(bits >> 4); ok = Put(out, &t, 1); }
        else if (ok && n % 4 == 3) { BYTE t[2] = { (BYTE)(bits >> 10), (BYTE)(bits >> 2) }; ok = Put(out, t, 2); }
        ok = ok && out->length >= 8 && memcmp(out->data, "LPRF", 4) == 0;
        if (!ok) Release(out);
    }
    Release(&all);
    return ok;
}

static int WriteKept(const wchar_t *settings, const Buffer *kept)
{
    Buffer all = { 0 }, now = { 0 };
    int ok = GetFileAttributesW(settings) == INVALID_FILE_ATTRIBUTES || ReadWhole(settings, &all);   // (never over one it cannot read)
    for (DWORD p = 0, end; ok && p < all.length; p = end)
    {
        end = LineEnd(&all, p);
        if (!IsKeptLine(&all, p, end)) ok = Put(&now, all.data + p, end - p);
    }
    if (ok && now.length && now.data[now.length - 1] != '\n') ok = Put(&now, "\n", 1);
    ok = ok && Put(&now, KEPT_LINE, sizeof KEPT_LINE - 1);
    for (DWORD i = 0; ok && i < kept->length; i += 3)
    {
        DWORD left = kept->length - i, v = (DWORD)kept->data[i] << 16 | (left > 1 ? (DWORD)kept->data[i + 1] << 8 : 0) | (left > 2 ? kept->data[i + 2] : 0);
        char t[4] = { base64[v >> 18], base64[v >> 12 & 63], left > 1 ? base64[v >> 6 & 63] : '=', left > 2 ? base64[v & 63] : '=' };
        ok = Put(&now, t, 4);
    }
    ok = ok && Put(&now, "\n", 1) && WriteWhole(settings, &now);
    Release(&all);
    Release(&now);
    return ok;
}

static int ReadWhole(const wchar_t *path, Buffer *b)
{
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return 0;
    LARGE_INTEGER size;
    int ok = GetFileSizeEx(h, &size) && size.QuadPart < 64 * 1024 * 1024;
    DWORD n = ok ? (DWORD)size.QuadPart : 0, read = 0;
    BYTE *d = n ? (BYTE *)HeapAlloc(GetProcessHeap(), 0, n) : NULL;
    if (ok && n) ok = d && ReadFile(h, d, n, &read, NULL) && read == n && Put(b, d, n);
    if (d) HeapFree(GetProcessHeap(), 0, d);
    CloseHandle(h);
    if (!ok) Release(b);
    return ok;
}

// written beside as <path>.new, then moved over <path>: a crash leaves the old file or the new one, never half of one
static int WriteWhole(const wchar_t *path, const Buffer *b)
{
    static wchar_t temp[32768];
    _snwprintf(temp, 32768, L"%ls.new", path);
    temp[32767] = 0;
    HANDLE h = CreateFileW(temp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) return 0;
    DWORD written = 0;
    int ok = WriteFile(h, b->data, b->length, &written, NULL) && written == b->length && FlushFileBuffers(h);
    CloseHandle(h);
    if (ok) ok = MoveFileExW(temp, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
    if (!ok) DeleteFileW(temp);
    return ok;
}

static int KeyExists(const wchar_t *key)
{
    HKEY k;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, key, 0, KEY_READ, &k) != ERROR_SUCCESS) return 0;
    RegCloseKey(k);
    return 1;
}

// the key, and its parent when nothing else is in it: 0 when the key is still there
static int DeleteKey(int i)
{
    LONG gone = RegDeleteTreeW(HKEY_CURRENT_USER, prefKeys[i]);
    if (gone != ERROR_SUCCESS && gone != ERROR_FILE_NOT_FOUND) return 0;
    HKEY k;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, prefParents[i], 0, KEY_READ, &k) == ERROR_SUCCESS)
    {
        DWORD subkeys = 1, values = 1;
        LONG r = RegQueryInfoKeyW(k, NULL, NULL, NULL, &subkeys, NULL, NULL, &values, NULL, NULL, NULL, NULL);
        RegCloseKey(k);
        if (r == ERROR_SUCCESS && subkeys == 0 && values == 0) RegDeleteKeyW(HKEY_CURRENT_USER, prefParents[i]);
    }
    return 1;
}

// ---- Who has them in place. The keys are the Windows user's, whichever copy of the game runs, so their state sits beside them -
// HKEY_CURRENT_USER\Software\LustreLauncher, value PrefsState, there only while a run has them in place - and is changed only
// under a mutex every copy shares. It holds the Lustre folder that owns them ("-": one that cannot be written, nothing kept), the
// phase, the keys left alone (bits: another program's key that could not be set aside whole, or any key when nothing is kept)
// and the runs using them (process ids). The phases: setup (another program's keys being set aside), install (the kept copy
// being put in place), run (the game has them), back (Unity's copy taken back, another program's keys being put back). Each
// step is recorded before it is made, so a run whose clean-up never ran is finished from where it stopped at the next start of
// any copy (Finish). A start while a run of the same Lustre folder goes joins it, and the last to end takes them back; a start of
// another one while one runs is refused.
#define STATE_KEY L"Software\\LustreLauncher"
#define MAX_RUNS 64
enum { SETUP, INSTALL, RUN, BACK };
static const wchar_t *const phaseNames[] = { L"setup", L"install", L"run", L"back" };
static wchar_t owner[32768];
static int phase, runCount, registered;
static DWORD leaveMask, runs[MAX_RUNS];
static HANDLE prefsLock;
static wchar_t ownName[MAX_PATH];

static int Lock(void)
{
    if (!prefsLock) prefsLock = CreateMutexW(NULL, FALSE, L"Local\\LustreUnityPrefs");
    if (!prefsLock) return 0;
    DWORD w = WaitForSingleObject(prefsLock, 30000);
    return w == WAIT_OBJECT_0 || w == WAIT_ABANDONED;               // (abandoned: a run that died holding it; now this one's)
}

static void Unlock(void)
{
    ReleaseMutex(prefsLock);
}

// a Lustre game process still running with that id (not one that ended, nor another program that got the id since)
static int Alive(DWORD pid)
{
    HANDLE h = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!h) return 0;
    int alive = WaitForSingleObject(h, 0) == WAIT_TIMEOUT;
    static wchar_t image[32768];
    DWORD n = 32768;
    if (alive && QueryFullProcessImageNameW(h, 0, image, &n))
    {
        wchar_t *base = wcsrchr(image, L'\\');
        alive = _wcsicmp(base ? base + 1 : image, ownName) == 0;
    }
    CloseHandle(h);
    return alive;
}

static wchar_t stateText[32768 + 64 + MAX_RUNS * 12];

// 1: read, 0: there is none, -1: it cannot be read
static int ReadState(void)
{
    DWORD size = sizeof(stateText) - 2 * sizeof(wchar_t);
    LONG r = RegGetValueW(HKEY_CURRENT_USER, STATE_KEY, L"PrefsState", RRF_RT_REG_MULTI_SZ, NULL, stateText, &size);
    if (r == ERROR_FILE_NOT_FOUND) return 0;
    if (r != ERROR_SUCCESS) return -1;
    DWORD n = size / sizeof(wchar_t);
    stateText[n] = stateText[n + 1] = 0;
    const wchar_t *f = stateText;
    owner[0] = 0;
    phase = -1;
    leaveMask = 0;
    runCount = 0;
    for (int i = 0; *f; i++, f += wcslen(f) + 1)
    {
        if (i == 0) { wcsncpy(owner, f, 32767); owner[32767] = 0; }
        else if (i == 1) { for (int k = 0; k < 4; k++) if (!wcscmp(f, phaseNames[k])) phase = k; }
        else if (i == 2) leaveMask = wcstoul(f, NULL, 10);
        else if (runCount < MAX_RUNS) { DWORD v = wcstoul(f, NULL, 10); if (v) runs[runCount++] = v; }
    }
    if (!owner[0]) wcscpy(owner, L"-");
    return phase < 0 ? -1 : 1;
}

static int WriteState(void)
{
    size_t p = 0, room = sizeof(stateText) / sizeof(wchar_t);
    p += _snwprintf(stateText + p, room - p, L"%ls", owner) + 1;
    p += _snwprintf(stateText + p, room - p, L"%ls", phaseNames[phase]) + 1;
    p += _snwprintf(stateText + p, room - p, L"%lu", (unsigned long)leaveMask) + 1;
    for (int i = 0; i < runCount; i++) p += _snwprintf(stateText + p, room - p, L"%lu", (unsigned long)runs[i]) + 1;
    stateText[p++] = 0;
    HKEY k;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, STATE_KEY, 0, NULL, 0, KEY_SET_VALUE, NULL, &k, NULL) != ERROR_SUCCESS) return 0;
    LONG r = RegSetValueExW(k, L"PrefsState", 0, REG_MULTI_SZ, (const BYTE *)stateText, (DWORD)(p * sizeof(wchar_t)));
    RegCloseKey(k);
    return r == ERROR_SUCCESS;
}

static int SetPhase(int p)
{
    phase = p;
    return WriteState();
}

// the runs in the state other than this one that still go
static void KeepRunningOthers(void)
{
    int k = 0;
    DWORD self = GetCurrentProcessId();
    for (int i = 0; i < runCount; i++)
        if (runs[i] != self && Alive(runs[i])) runs[k++] = runs[i];
    runCount = k;
}

static int Left(int i)
{
    return (leaveMask >> i) & 1;
}

static void KeptFile(wchar_t *out)
{
    _snwprintf(out, 32768, L"%ls\\settings.ini", owner);
    out[32767] = 0;
}

// ---- another program's key set aside: a Serialize'd copy beside the state
static const wchar_t *const otherValues[PREF_KEYS] = { L"Other1", L"Other2" };

static int HasOther(int i)
{
    return RegGetValueW(HKEY_CURRENT_USER, STATE_KEY, otherValues[i], RRF_RT_REG_BINARY, NULL, NULL, NULL) == ERROR_SUCCESS;
}

static int ReadOther(int i, Buffer *b)
{
    DWORD n = 0;
    if (RegGetValueW(HKEY_CURRENT_USER, STATE_KEY, otherValues[i], RRF_RT_REG_BINARY, NULL, NULL, &n) != ERROR_SUCCESS) return 0;
    BYTE *d = (BYTE *)HeapAlloc(GetProcessHeap(), 0, n + 1);
    int ok = d && RegGetValueW(HKEY_CURRENT_USER, STATE_KEY, otherValues[i], RRF_RT_REG_BINARY, NULL, d, &n) == ERROR_SUCCESS && Put(b, d, n);
    if (d) HeapFree(GetProcessHeap(), 0, d);
    if (!ok) Release(b);
    return ok;
}

static int WriteOther(int i, const Buffer *b)
{
    HKEY k;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, STATE_KEY, 0, NULL, 0, KEY_SET_VALUE, NULL, &k, NULL) != ERROR_SUCCESS) return 0;
    LONG r = RegSetValueExW(k, otherValues[i], 0, REG_BINARY, b->data, b->length);
    RegCloseKey(k);
    return r == ERROR_SUCCESS;
}

static int DeleteOther(int i)
{
    LONG r = RegDeleteKeyValueW(HKEY_CURRENT_USER, STATE_KEY, otherValues[i]);
    return r == ERROR_SUCCESS || r == ERROR_FILE_NOT_FOUND;
}

// run -> back: the copy Unity wrote (a key that differs from the kept copy; the later of two, one with values before an empty
// one) becomes the owner's kept one, then the keys go. 0: it could not be saved - nothing changes, the next start tries
// again. An owner folder that is gone has nowhere to keep them.
static int TakeBack(void)
{
    DWORD a = GetFileAttributesW(owner);
    if (wcscmp(owner, L"-") != 0 && a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY))
    {
        static wchar_t kept[32768];
        KeptFile(kept);
        Buffer saved = { 0 }, best = { 0 };
        int haveSaved = ReadKept(kept, &saved), found = 0, bestEmpty = 0;
        FILETIME bestTime = { 0, 0 };
        for (int i = 0; i < PREF_KEYS; i++)
        {
            Buffer b = { 0 };
            FILETIME t;
            if (Left(i) || !Serialize(prefKeys[i], &b, &t, NULL)) continue;
            int same = haveSaved && b.length == saved.length && memcmp(b.data, saved.data, b.length) == 0, empty = b.length <= 8;
            int better = !found || (bestEmpty && !empty) || (bestEmpty == empty && CompareFileTime(&t, &bestTime) >= 0);
            if (!same && better)
            {
                Release(&best);
                best = b;
                bestTime = t;
                bestEmpty = empty;
                found = 1;
            }
            else Release(&b);
        }
        int ok = !found || WriteKept(kept, &best);                    // (an emptied one too: PlayerPrefs.DeleteAll)
        Release(&best);
        Release(&saved);
        if (!ok) return 0;
    }
    for (int i = 0; i < PREF_KEYS; i++)
        if (!Left(i) && !DeleteKey(i)) return 0;
    return SetPhase(BACK);
}

// back: another program's keys return, then the state goes. 0: one could not be put back whole -
// its copy and the state stay for the next start.
static int PutOthersBack(void)
{
    for (int i = 0; i < PREF_KEYS; i++)
    {
        if (Left(i) || !HasOther(i)) continue;
        Buffer o = { 0 };
        int ok = ReadOther(i, &o) && Restore(&o, prefKeys[i]);   // (an empty key: Restore makes it)
        Release(&o);
        if (!ok || !DeleteOther(i)) return 0;
    }
    RegDeleteTreeW(HKEY_CURRENT_USER, STATE_KEY);
    return 1;
}

// finishes what the state's run left, from its phase on: setup (another program's keys being set aside: those with a copy come
// back), install (the kept copy being put in place: it goes), run (the game had them: taken back), back. 0: it could not be
// finished; what is left stays for the next try.
static int Finish(void)
{
    if (phase == SETUP)
        for (int i = 0; i < PREF_KEYS; i++)
            if (!Left(i) && HasOther(i) && !DeleteKey(i)) return 0;
    if (phase == INSTALL)
    {
        for (int i = 0; i < PREF_KEYS; i++)
            if (!Left(i) && !DeleteKey(i)) return 0;
        if (!SetPhase(BACK)) return 0;
    }
    if (phase == RUN && !TakeBack()) return 0;
    return PutOthersBack();
}

static void Refuse(const wchar_t *what, const wchar_t *detail)
{
    wchar_t text[1200];
    _snwprintf(text, 1200, what, detail);
    text[1199] = 0;
    Tell(text);
}

// 0: the game must not start (the user was told why)
static int PutPrefsInPlace(void)
{
    static const wchar_t *const cannotWrite = L"Lustre could not record its engine prefs in the registry (%ls).";
    if (!Lock())
    {
        Refuse(L"Another start of Lustre holds the engine prefs' lock%ls. Try again in a moment.", L"");
        return 0;
    }
    int r = ReadState();
    if (r < 0) { Unlock(); Refuse(L"Lustre could not read the engine prefs' state (HKEY_CURRENT_USER\\%ls).", STATE_KEY); return 0; }
    const wchar_t *me = keepPrefs ? userDir : L"-";
    if (r > 0)
    {
        KeepRunningOthers();
        if (phase == RUN && runCount > 0)
        {
            if (_wcsicmp(owner, me) != 0)
            {
                Unlock();
                Refuse(L"Another copy of Lustre is running (its files are in %ls), and both would use the same engine prefs. "
                       L"Close it, then start this one.", owner);
                return 0;
            }
            if (runCount < MAX_RUNS) runs[runCount++] = GetCurrentProcessId();   // (a run of this Lustre folder: join it)
            int ok = WriteState();
            Unlock();
            if (!ok) Refuse(cannotWrite, STATE_KEY);
            return registered = ok;
        }
        if (!Finish())
        {
            Unlock();
            Refuse(L"Lustre could not take back the engine prefs of its last run (to %ls). Make room there, or make it "
                   L"writable, and start again.", owner);
            return 0;
        }
    }
    // another program's key: set aside for the run when it can be whole; else, or when nothing can be kept, left alone
    wcscpy(owner, me);
    leaveMask = 0;
    for (int i = 0; i < PREF_KEYS; i++)
    {
        if (!KeyExists(prefKeys[i])) continue;
        DWORD subkeys = 1;
        Buffer b = { 0 };
        if (!keepPrefs || HasOther(i) || !Serialize(prefKeys[i], &b, NULL, &subkeys) || subkeys != 0) leaveMask |= 1u << i;
        Release(&b);
    }
    runs[0] = GetCurrentProcessId();
    runCount = 1;
    int ok = SetPhase(SETUP);
    for (int i = 0; ok && i < PREF_KEYS; i++)
    {
        if (Left(i) || !KeyExists(prefKeys[i])) continue;
        Buffer b = { 0 };
        if (Serialize(prefKeys[i], &b, NULL, NULL) && WriteOther(i, &b)) ok = DeleteKey(i);
        else { leaveMask |= 1u << i; ok = WriteState(); }                  // (it could not be copied: left as it is)
        Release(&b);
    }
    if (ok) ok = SetPhase(INSTALL);
    if (ok && keepPrefs)
    {
        static wchar_t kept[32768];
        KeptFile(kept);
        Buffer saved = { 0 };
        if (ReadKept(kept, &saved))
            for (int i = 0; ok && i < PREF_KEYS; i++)
                if (!Left(i)) ok = Restore(&saved, prefKeys[i]);
        Release(&saved);
    }
    if (ok) ok = SetPhase(RUN);
    if (!ok)
    {
        Finish();                                                         // (undone as far as it goes; the rest at the next start)
        Unlock();
        Refuse(L"Lustre could not put its engine prefs in place (%ls).", owner);
        return 0;
    }
    Unlock();
    return registered = 1;
}

static void RemoveEmptyProfileFolder(void);

// What follows the player's end: the last run using the prefs takes them back. Exported, so that PcArgs.Exit - which ends this
// process at once, before UnityMain2 returns - can call it first (GetProcAddress on the executable); runs once. When it cannot be
// done (no lock, a full disk) the state stays and the next start finishes it.
__declspec(dllexport) void LustreLauncherAfterRun(void)
{
    if (InterlockedExchange(&afterRunDone, 1)) return;
    if (registered && Lock())
    {
        if (ReadState() > 0)
        {
            KeepRunningOthers();
            if (phase == RUN && runCount > 0) WriteState();
            else Finish();
        }
        Unlock();
    }
    RemoveEmptyProfileFolder();
}

// A game process that starts this executable again (the first start's restart, a relaunch with other flags) quits as the new
// one starts: the new one waits for it to end - its clean-up takes the prefs back - before it puts them in place again.
static void WaitForTheEarlierGame(void)
{
    wchar_t v[32];
    DWORD n = GetEnvironmentVariableW(L"LUSTRE_LAUNCHER_PID", v, 32), self = GetCurrentProcessId();
    if (n > 0 && n < 32)
    {
        DWORD pid = (DWORD)wcstoul(v, NULL, 10);
        HANDLE h = pid && pid != self ? OpenProcess(SYNCHRONIZE, FALSE, pid) : NULL;
        if (h)
        {
            WaitForSingleObject(h, 60000);
            CloseHandle(h);
        }
    }
    _snwprintf(v, 32, L"%lu", (unsigned long)self);
    v[31] = 0;
    SetEnvironmentVariableW(L"LUSTRE_LAUNCHER_PID", v);
}

static void RemoveEmptyProfileFolder(void)
{
    PWSTR low = NULL;
    if (SHGetKnownFolderPath(&FOLDERID_LocalAppDataLow, 0, NULL, &low) == S_OK)
    {
        wchar_t dir[MAX_PATH * 2];
        _snwprintf(dir, MAX_PATH * 2, L"%ls\\%ls\\%ls", low, LUSTRE_COMPANY, LUSTRE_PRODUCT);
        dir[MAX_PATH * 2 - 1] = 0;
        RemoveDirectoryW(dir);                                            // (only empty folders go)
        _snwprintf(dir, MAX_PATH * 2, L"%ls\\%ls", low, LUSTRE_COMPANY);
        dir[MAX_PATH * 2 - 1] = 0;
        RemoveDirectoryW(dir);
    }
    if (low) CoTaskMemFree(low);
}

// `arg` is the flag `name` (no dashes) as PcArgs reads flags: any number of leading dashes, any case. Returns 1 for `-name`,
// 2 for `-name=value` (*value set), 0 otherwise.
static int Flag(const wchar_t *arg, const wchar_t *name, const wchar_t **value)
{
    if (arg[0] != L'-') return 0;
    while (*arg == L'-') arg++;
    size_t n = wcslen(name);
    if (_wcsnicmp(arg, name, n) != 0) return 0;
    if (arg[n] == 0) return 1;
    if (arg[n] == L'=') { if (value) *value = arg + n + 1; return 2; }
    return 0;
}

// a file can be made in `dir` (it may exist and still be read-only); the probe has a name of its own and is made only when no
// file has it, so nothing already in the folder is touched
static int CanWrite(const wchar_t *dir)
{
    static wchar_t probe[32768];
    _snwprintf(probe, 32768, L"%ls\\.lustre-write-test-%lu-%lu", dir, (unsigned long)GetCurrentProcessId(), (unsigned long)GetTickCount());
    probe[32767] = 0;
    HANDLE h = CreateFileW(probe, GENERIC_WRITE, 0, NULL, CREATE_NEW, FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, NULL);
    if (h == INVALID_HANDLE_VALUE) return 0;
    CloseHandle(h);
    return 1;
}

// After the prefs are in place: a second copy of this executable gets a handle to this process (the only handle it inherits) and
// runs the after-run clean-up once the process ends, whatever ends it: Unity's own end inside UnityMain2 (its graphics start
// failing ends the process with exit() or ExitProcess: nothing after UnityMain2 runs), a crash, a kill. It changes nothing when
// the game did the clean-up itself (no state left) or another run of the same Lustre folder still goes (KeepRunningOthers). When it
// cannot be started, a run that ends that way leaves the keys for the next start to finish, as before. The watcher inherits that one
// handle and nothing else: where the handle list cannot be set up it is not started (the next start finishes such a run).
static void StartAfterRunWatch(void)
{
    HANDLE self = NULL;
    if (!DuplicateHandle(GetCurrentProcess(), GetCurrentProcess(), GetCurrentProcess(), &self, SYNCHRONIZE, TRUE, 0)) return;
    static wchar_t exe[32768], line[32768 + 64];
    DWORD n = GetModuleFileNameW(NULL, exe, 32768);
    if (n > 0 && n < 32768)
    {
        _snwprintf(line, 32768 + 64, L"\"%ls\" --lustre-after-run=%llu", exe, (unsigned long long)(ULONG_PTR)self);
        line[32768 + 63] = 0;
        SIZE_T size = 0;
        InitializeProcThreadAttributeList(NULL, 1, 0, &size);
        LPPROC_THREAD_ATTRIBUTE_LIST list = (LPPROC_THREAD_ATTRIBUTE_LIST)HeapAlloc(GetProcessHeap(), 0, size);
        int initialized = list && InitializeProcThreadAttributeList(list, 1, 0, &size);
        if (initialized && UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST, &self, sizeof self, NULL, NULL))
        {
            STARTUPINFOEXW si;
            ZeroMemory(&si, sizeof si);
            si.StartupInfo.cb = sizeof si;
            si.lpAttributeList = list;
            PROCESS_INFORMATION pi;
            DWORD flags = CREATE_NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT;
            // out of the game's job when the job allows it, so a job that ends with the game does not end the clean-up too
            BOOL started = CreateProcessW(exe, line, NULL, NULL, TRUE, flags | CREATE_BREAKAWAY_FROM_JOB, NULL, NULL, &si.StartupInfo, &pi)
                           || CreateProcessW(exe, line, NULL, NULL, TRUE, flags, NULL, NULL, &si.StartupInfo, &pi);
            if (started) { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
        }
        if (initialized) DeleteProcThreadAttributeList(list);
        if (list) HeapFree(GetProcessHeap(), 0, list);
    }
    CloseHandle(self);
}

// --lustre-after-run=<handle>: the watching copy (StartAfterRunWatch). It touches nothing unless the wait shows the game process
// ended: a handle that is not one (a start by hand, a wrong number) fails the wait and leaves everything to the next start.
static int AfterRunWatch(HANDLE game)
{
    DWORD waited = WaitForSingleObject(game, INFINITE);
    CloseHandle(game);
    if (waited != WAIT_OBJECT_0) return 1;
    registered = 1;                                                       // (the run it watches had them in place)
    LustreLauncherAfterRun();
    return 0;
}

// Whether the command line asks for one of the runs that tell the terminal something and start no game (PcArgs.ToTerminal), or for one without a window.
static int Tells(void)
{
    static const wchar_t *const flags[] = { L"help", L"prepare", L"natdex-forget", L"batchmode" };
    int count = 0, found = 0;
    LPWSTR *args = CommandLineToArgvW(GetCommandLineW(), &count);
    for (int i = 1; args && i < count; i++)
        for (size_t f = 0; f < sizeof flags / sizeof *flags; f++) found |= Flag(args[i], flags[f], NULL);
    if (args) LocalFree(args);
    return found;
}

// Unity puts its log in the place of the standard output when it starts. A run that tells something keeps the file or pipe it was
// given under another handle, whose number the game reads (LUSTRE_STDOUT; PcArgs.ToTerminal), as Lustre.sh does on Linux.
static void KeepOutput(void)
{
    HANDLE given = GetStdHandle(STD_OUTPUT_HANDLE), kept = NULL;
    DWORD kind = given && given != INVALID_HANDLE_VALUE ? GetFileType(given) : FILE_TYPE_UNKNOWN;
    wchar_t number[32];
    if (!Tells() || (kind != FILE_TYPE_DISK && kind != FILE_TYPE_PIPE) ||
        !DuplicateHandle(GetCurrentProcess(), given, GetCurrentProcess(), &kept, 0, FALSE, DUPLICATE_SAME_ACCESS))
    {
        SetEnvironmentVariableW(L"LUSTRE_STDOUT", NULL);
        return;
    }
    _snwprintf(number, 32, L"%llu", (unsigned long long)(ULONG_PTR)kept);
    number[31] = 0;
    SetEnvironmentVariableW(L"LUSTRE_STDOUT", number);
}

// A release with a program\ folder: the executable in the Lustre folder starts the one in program\ with the same command line and
// waits for it, as whoever started it does (Steam). 0: there is none, this one is the game.
static int StartInProgram(const wchar_t *folder, int *code)
{
    static wchar_t path[32768], line[32768];
    _snwprintf(path, 32768, L"%ls\\UnityPlayer.dll", folder);
    path[32767] = 0;
    if (GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES) return 0;
    _snwprintf(path, 32768, L"%ls\\program\\Lustre.exe", folder);
    path[32767] = 0;
    if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) return 0;
    const wchar_t *rest = GetCommandLineW();                              // (after this executable's own name)
    if (*rest == L'"') { rest++; while (*rest && *rest != L'"') rest++; if (*rest) rest++; }
    else while (*rest && *rest != L' ' && *rest != L'\t') rest++;
    _snwprintf(line, 32768, L"\"%ls\"%ls", path, rest);
    line[32767] = 0;
    STARTUPINFOW si;
    GetStartupInfoW(&si);                                                 // (minimised, on another desktop: as this one was)
    si.lpReserved = NULL;
    si.cbReserved2 = 0;
    si.lpReserved2 = NULL;
    si.dwFlags &= ~STARTF_USESTDHANDLES;
    // What it says goes to the console of the program that started it - this one, which has none of its own: it takes the terminal's (not
    // for a game: closing the terminal would end this one). Where the output goes to a file or a pipe, that is handed on.
    BOOL inherit = FALSE;
    if (Tells())
    {
        si.hStdInput = NULL;
        si.hStdOutput = GetStdHandle(STD_OUTPUT_HANDLE);
        si.hStdError = GetStdHandle(STD_ERROR_HANDLE);
        DWORD kind = si.hStdOutput && si.hStdOutput != INVALID_HANDLE_VALUE ? GetFileType(si.hStdOutput) : FILE_TYPE_UNKNOWN;
        if (kind == FILE_TYPE_DISK || kind == FILE_TYPE_PIPE)
        {
            SetHandleInformation(si.hStdOutput, HANDLE_FLAG_INHERIT, HANDLE_FLAG_INHERIT);
            si.dwFlags |= STARTF_USESTDHANDLES;
            inherit = TRUE;
        }
        else AttachConsole(ATTACH_PARENT_PROCESS);                        // (it would put the console in the place of the file or pipe)
    }
    PROCESS_INFORMATION pi;
    *code = 1;
    if (!CreateProcessW(path, line, NULL, NULL, inherit, 0, NULL, NULL, &si, &pi)) { Fail(L"program\\Lustre.exe did not start", GetLastError()); return 1; }
    AllowSetForegroundWindow(pi.dwProcessId);
    CloseHandle(pi.hThread);
    WaitForSingleObject(pi.hProcess, INFINITE);
    DWORD ended = 1;
    GetExitCodeProcess(pi.hProcess, &ended);
    CloseHandle(pi.hProcess);
    *code = (int)ended;
    return 1;
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, LPWSTR commandLine, int show)
{
    (void)previous;
    static wchar_t exe[32768];
    DWORD n = GetModuleFileNameW(NULL, exe, 32768);
    if (n == 0 || n >= 32768) { Fail(L"its own path is unknown", GetLastError()); return 1; }
    wchar_t *slash = wcsrchr(exe, L'\\');
    wcsncpy(ownName, slash ? slash + 1 : exe, MAX_PATH - 1);
    {
        int count = 0;
        LPWSTR *args = CommandLineToArgvW(GetCommandLineW(), &count);
        const wchar_t *value = NULL;
        ULONG_PTR game = args && count == 2 && Flag(args[1], L"lustre-after-run", &value) == 2 ? (ULONG_PTR)_wcstoui64(value, NULL, 10) : 0;
        if (args) LocalFree(args);
        if (game) return AfterRunWatch((HANDLE)game);
    }
    if (slash) *slash = 0;                                                // exe = the folder of the program
    int ended;
    if (StartInProgram(exe, &ended)) return ended;
    WaitForTheEarlierGame();

    // the Lustre folder, in PcPaths' order: BDSP_USER_DIR, else --user-dir <folder> / --user-dir=<folder>, else RecompLauncher's
    // (RECOMPLAUNCHER_DATA), else this one's own
    static wchar_t user[32768], lustre[32768];
    wcscpy(lustre, exe);
    wchar_t *last = wcsrchr(lustre, L'\\');
    if (last && _wcsicmp(last + 1, L"program") == 0) *last = 0;
    DWORD envLength = GetEnvironmentVariableW(L"BDSP_USER_DIR", user, 32768);
    int fromEnv = envLength > 0 && envLength < 32768;
    if (!fromEnv) user[0] = 0;
    int argc = 0, hasLog = 0;
    LPWSTR *argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    for (int i = 1; argv && i < argc; i++)
    {
        const wchar_t *value = NULL;
        int f;
        if (Flag(argv[i], L"logFile", NULL)) hasLog = 1;
        else if ((f = Flag(argv[i], L"user-dir", &value)) != 0)
        {
            if (f == 1) value = i + 1 < argc ? argv[++i] : L"";
            if (!fromEnv) { wcsncpy(user, value, 32767); user[32767] = 0; }
        }
    }
    if (argv) LocalFree(argv);
    if (!user[0])                                 // (also a last --user-dir with no folder: the default, as PcPaths)
    {
        DWORD given = GetEnvironmentVariableW(L"RECOMPLAUNCHER_DATA", user, 32768);
        if (given == 0 || given >= 32768) wcscpy(user, lustre);
    }
    user[32767] = 0;
    static wchar_t full[32768];
    if (GetFullPathNameW(user, 32768, full, NULL) - 1 < 32767) wcscpy(user, full);

    static wchar_t cache[32768], logs[32768];
    _snwprintf(logs, 32768, L"%ls\\logs", user);
    logs[32767] = 0;
    _snwprintf(cache, 32768, L"%ls\\cache", user);
    cache[32767] = 0;
    int r = SHCreateDirectoryExW(NULL, cache, NULL);
    int moved = (r == ERROR_SUCCESS || r == ERROR_ALREADY_EXISTS) && CanWrite(user) && CanWrite(cache);
    if (moved) CreateDirectoryW(logs, NULL);
    wcscpy(userDir, user);
    keepPrefs = moved;
    if (moved)
    {
        SetEnvironmentVariableW(L"TEMP", cache);
        SetEnvironmentVariableW(L"TMP", cache);
    }

    size_t len = wcslen(commandLine) + wcslen(logs) + 64;
    wchar_t *line = (wchar_t *)HeapAlloc(GetProcessHeap(), 0, len * sizeof(wchar_t));
    if (!line) { Fail(L"out of memory", GetLastError()); return 1; }
    if (hasLog) _snwprintf(line, len, L"%ls", commandLine);
    else if (moved) _snwprintf(line, len, L"-logFile \"%ls\\Lustre.log\" %ls", logs, commandLine);
    else _snwprintf(line, len, L"-logFile - %ls", commandLine);
    line[len - 1] = 0;

    static wchar_t dll[32768];
    _snwprintf(dll, 32768, L"%ls\\UnityPlayer.dll", exe);
    dll[32767] = 0;
    HMODULE player = LoadLibraryExW(dll, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!player) { Fail(L"UnityPlayer.dll did not load", GetLastError()); return 1; }
    UnityMain2Fn unityMain = (UnityMain2Fn)(void *)GetProcAddress(player, "UnityMain2");
    if (!unityMain) { Fail(L"UnityPlayer.dll has no UnityMain2", GetLastError()); return 1; }

    if (!PutPrefsInPlace()) return 1;
    StartAfterRunWatch();
    KeepOutput();
    int code = unityMain(instance, NULL, line, show);
    LustreLauncherAfterRun();
    return code;
}
