// SPDX-License-Identifier: GPL-3.0-or-later
// Lustre's front end for the Kraken decoder of ooz (kraken.cpp, bitknit.cpp, lzna.cpp, compiled as published): one process that decodes
// block after block for the game's National Dex import.
//
//   ooz serve      stdout first says "LUSTOOZ1". Then, for each block:
//                  stdin   uint32 length, uint32 decoded length, the block
//                  stdout  uint32 0 and the decoded bytes, or uint32 1: refused; the program then ends
//                  End of stdin ends it (the game closed it, or is gone).
//
// ooz does not check damaged input everywhere. So after a block it refuses, or a fault, nothing goes on in this process: the game starts
// a new one. Numbers are little endian. It opens no files and no window.
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <fcntl.h>
#include <io.h>
#else
#include <fcntl.h>
#include <signal.h>
#include <unistd.h>
#endif

int Kraken_Decompress(const uint8_t *src, size_t src_len, uint8_t *dst, size_t dst_len);

namespace {
const uint32_t kLargest = 512u << 20;      // (TrinityArchive and GfPack ask for less)
const size_t kAfter = 64;                  // ooz writes up to this far behind the decoded bytes
const size_t kGuard = 4096;                // a block that wrote farther is refused
const uint32_t kKeep = 32u << 20;          // buffers above this are given back after their block

const char kRefused[4] = {1, 0, 0, 0};

[[noreturn]] void Leave(int code) {
#ifdef _WIN32
  ExitProcess(code);
#else
  _exit(code);
#endif
}

// (nothing is buffered here: every answer is flushed, and this one goes past stdio)
[[noreturn]] void Refuse() {
#ifdef _WIN32
  DWORD n;
  WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), kRefused, 4, &n, nullptr);
#else
  if (write(1, kRefused, 4) != 4) _exit(3);
#endif
  Leave(2);
}

volatile bool decoding;
[[noreturn]] void Fault() { if (decoding) Refuse(); Leave(3); }

#ifdef _WIN32
LONG WINAPI OnFault(EXCEPTION_POINTERS *) { Fault(); }
#else
void OnSignal(int) { Fault(); }
#endif

bool Get(void *to, size_t n) { return fread(to, 1, n, stdin) == n; }
bool Put(const void *from, size_t n) { return fwrite(from, 1, n, stdout) == n; }

struct Buffer {
  uint8_t *data = nullptr;
  size_t size = 0;
  void Need(size_t n) {
    if (n <= size) return;
    free(data);
    data = static_cast<uint8_t *>(malloc(n));
    size = data ? n : 0;
    if (!data) Refuse();
  }
  void Trim() { if (size > kKeep) { free(data); data = nullptr; size = 0; } }
};
}  // namespace

int main(int argc, char **argv) {
  if (argc != 2 || strcmp(argv[1], "serve") != 0) {
    fputs("This program unpacks Kraken-compressed game data for Lustre, which starts it by itself.\n", stderr);
    return 1;
  }
#ifdef _WIN32
  SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);
  SetUnhandledExceptionFilter(OnFault);
  _setmode(0, _O_BINARY);
  _setmode(1, _O_BINARY);
#else
#ifdef __APPLE__
  const int faults[] = {SIGSEGV, SIGBUS, SIGFPE, SIGILL, SIGABRT, SIGTRAP};      // (a damaged heap ends in the last one there)
#else
  const int faults[] = {SIGSEGV, SIGBUS, SIGFPE, SIGILL, SIGABRT};
#endif
  for (int s : faults) signal(s, OnSignal);
#ifdef F_SETPIPE_SZ
  fcntl(0, F_SETPIPE_SZ, 1 << 20);
  fcntl(1, F_SETPIPE_SZ, 1 << 20);
#endif
#endif
  if (!Put("LUSTOOZ1", 8) || fflush(stdout)) return 3;
  Buffer in, out;
  for (;;) {
    uint8_t head[8];
    size_t got = fread(head, 1, 8, stdin);
    if (got == 0) return 0;
    if (got != 8) return 3;
    auto number = [&](int i) { return head[i] | uint32_t(head[i + 1]) << 8 | uint32_t(head[i + 2]) << 16 | uint32_t(head[i + 3]) << 24; };
    const uint32_t length = number(0), decoded = number(4);
    if (length < 2 || length > kLargest || decoded == 0 || decoded > kLargest) Refuse();
    in.Need(size_t(length) + kAfter);
    out.Need(size_t(decoded) + kAfter + kGuard);
    if (!Get(in.data, length)) return 3;
    memset(in.data + length, 0, kAfter);
    memset(out.data, 0, size_t(decoded) + kAfter);
    uint8_t *guard = out.data + decoded + kAfter;
    memset(guard, 0xA5, kGuard);
    decoding = true;
    if (Kraken_Decompress(in.data, length, out.data, decoded) != int(decoded)) Refuse();
    for (size_t i = 0; i < kGuard; i++) if (guard[i] != 0xA5) Refuse();
    decoding = false;
    const uint8_t fine[4] = {0, 0, 0, 0};
    if (!Put(fine, 4) || !Put(out.data, decoded) || fflush(stdout)) return 3;
    in.Trim();
    out.Trim();
  }
}
