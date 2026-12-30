// Copyright (c) 2026 LustreBot (Lustre)
// SPDX-License-Identifier: MIT
//
// Fuzz test for lustre_kraken.cpp. Any answer is right as long as nothing outside the buffers is touched, nothing takes long, and the same input gives the
// same output whatever was in the output buffer before (so no byte of unknown content gets into it).
//
//   fuzz <folder with *.test> <seconds> [seed]     random changes to valid blocks and lists, blocks cut off, two blocks put together, random bytes in a valid frame.
//   With -DGUIDED and -fsanitize=fuzzer: the entry for clang's coverage-guided fuzzer instead (first input byte: 0 list, else block).
// Build it with -fsanitize=address,undefined -fno-sanitize-recover=all together with ../lustre_kraken.cpp (see fuzz.sh).
#include "../lustre_kraken.h"
#include <chrono>
#include <memory>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <string>
#include <vector>
typedef std::vector<uint8_t> Data;

static double now() { return std::chrono::duration<double>(std::chrono::steady_clock::now().time_since_epoch()).count(); }

// Buffers of exactly the stated size, so that the address checker sees every step outside. Returns the decoder's answer.
static int once(const Data &in, uint32_t size, bool list, Data *result, uint8_t before) {
  std::unique_ptr<uint8_t[]> from(new uint8_t[in.size()]), to(new uint8_t[size]);
  if (!in.empty()) memcpy(from.get(), in.data(), in.size());
  if (size) memset(to.get(), before, size);
  uint32_t used = 0, made = size;
  int r = list ? lustre_kraken_list(from.get(), (uint32_t)in.size(), to.get(), size, &used, &made) : lustre_kraken(from.get(), (uint32_t)in.size(), to.get(), size);
  if (r < 0 || r > 2) { printf("answer %d\n", r); abort(); }
  if (!r && list && (used > in.size() || made > size)) { puts("used or made more than there is"); abort(); }
  if (result) result->assign(to.get(), to.get() + (r ? 0 : made));
  return r;
}
static int check(const Data &in, uint32_t size, bool list, bool twice) {
  Data a, b; int r = once(in, size, list, twice ? &a : 0, 0x00);
  if (twice && !r && (once(in, size, list, &b, 0xA5) || a != b)) { puts("two runs, two results"); abort(); }
  return r;
}

#ifdef GUIDED
extern "C" int LLVMFuzzerTestOneInput(const uint8_t *data, size_t n) {
  if (n < 4) return 0;
  uint32_t size = data[1] | data[2] << 8 | (data[3] & 7) << 16; Data in(data + 4, data + n); check(in, size + (data[0] != 0), data[0] == 0, true); return 0; }
#else
static uint64_t state;
static uint32_t below(uint32_t n) { state += 0x9E3779B97F4A7C15ull; uint64_t z = state; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9ull; z = (z ^ z >> 27) * 0x94D049BB133111EBull; return n ? (uint32_t)((z ^ z >> 31) % n) : 0; }
struct Case { Data in; uint32_t size; bool list; };
static std::vector<Case> cases;

static void read_cases(const std::string &path, bool list) {
  FILE *f = fopen(path.c_str(), "rb"); if (!f) { printf("cannot read %s\n", path.c_str()); exit(2); }
  Data d; uint8_t b[65536]; for (size_t n; (n = fread(b, 1, sizeof b, f)) > 0;) d.insert(d.end(), b, b + n); fclose(f);
  auto number = [&](size_t p) { uint32_t v; memcpy(&v, &d[p], 4); return v; };
  for (size_t p = 5; p < d.size();) { uint32_t name = number(p), in = number(p + 4), out = number(p + 8); p += 12 + name; uint32_t size = out; if (out == 0xFFFFFFFFu) { size = number(p); p += 4; out = 0; }
    if (size <= 400000) cases.push_back({Data(d.begin() + p, d.begin() + p + in), size, list});
    p += in + out; }
}
// A place to change: mostly where headers and tables are
static uint32_t place(uint32_t n) { switch (below(4)) { case 0: return below(n); case 1: return below(n < 16 ? n : 16); case 2: return below(n < 200 ? n : 200); default: return n - 1 - below(n < 64 ? n : 64); } }
static void change(Data &x) {
  for (uint32_t times = 1 + (below(2) ? 0 : below(8)); times--;) { if (x.empty()) return; uint32_t n = (uint32_t)x.size(), at = place(n);
    switch (below(9)) {
      case 0: case 1: x[at] ^= (uint8_t)(1 << below(8)); break;
      case 2: x[at] = (uint8_t)below(256); break;
      case 3: x[at] = (uint8_t)(x[at] + (below(2) ? 1 : 255)); break;                                      // sizes that are one off
      case 4: x[at] = below(2) ? 0xFF : 0; if (at + 1 < n && below(2)) x[at + 1] = x[at]; break;
      case 5: x.erase(x.begin() + at, x.begin() + at + 1 + below(n - at < 4 ? n - at : 4)); break;
      case 6: x.insert(x.begin() + at, 1 + below(4), (uint8_t)below(256)); break;
      case 7: { uint32_t m = 1 + below(n - at < 300 ? n - at : 300), from = below(n - m + 1); memmove(&x[at], &x[from], m); break; }
      default: for (uint32_t m = 1 + below(n - at < 40 ? n - at : 40); m--;) x[at + m] = (uint8_t)below(256); } }
}
// Random or changed content behind a frame whose sizes are right, so that it gets past the first checks.
static Case framed() {
  const Case &a = cases[below((uint32_t)cases.size())]; Data x;
  if (below(2)) { x.resize(below(3) ? below(300) : below(9000)); for (auto &b : x) b = (uint8_t)below(256); } else { x = a.in; change(x); }
  if (x.size() > 100000) x.resize(100000);
  if (below(3) == 0) { uint32_t kind = below(6), made = (uint32_t)x.size() + 1 + below(below(2) ? 60 : 30000); uint64_t v = (uint64_t)kind << 36 | (uint64_t)(made - 1) << 18 | x.size();   // as a list of any kind
    if (kind) { uint8_t h[5]; for (int i = 0; i < 5; i++) h[i] = (uint8_t)(v >> (32 - 8 * i)); x.insert(x.begin(), h, h + 5); } }
  uint32_t n = (uint32_t)x.size(), size = n + 4 + below(below(2) ? 500 : 120000); if (size > 131072) size = 131072;
  if (below(4) == 0) { if (n < 5 || size <= n) return {x, size, true}; uint32_t p = n - 1; uint8_t h[5] = {12, (uint8_t)(below(2) ? 6 : 10), (uint8_t)(p >> 16), (uint8_t)(p >> 8), (uint8_t)p}; x.insert(x.begin(), h, h + 5); return {x, size, false}; }
  uint32_t v = 0x800000 | below(2) << 19 | n, p = n + 2; uint8_t h[8] = {12, (uint8_t)(below(2) ? 6 : 10), (uint8_t)(p >> 16), (uint8_t)(p >> 8), (uint8_t)p, (uint8_t)(v >> 16), (uint8_t)(v >> 8), (uint8_t)v};
  x.insert(x.begin(), h, h + 8); return {x, size, false};
}
int main(int c, char **v) {
  if (c < 3) return 2;
  std::string f = v[1]; read_cases(f + "/made_lists.test", true); read_cases(f + "/real_lists.test", true); read_cases(f + "/made_blocks.test", false); read_cases(f + "/real_blocks.test", false);
  state = c > 3 ? strtoull(v[3], 0, 10) * 0x2545F4914F6CDD1Dull : 1; double slowest = 0; long taken = 0, refused = 0;
  if (c > 4) {   // every length of the shorter cases
    for (const Case &k : cases) for (size_t n = k.in.size() > 3000 ? k.in.size() - 3000 : 0; n <= k.in.size(); n++) check(Data(k.in.begin(), k.in.begin() + n), k.size, k.list, false);
    puts("cut at every length: done"); fflush(stdout); }
  const double until = now() + atof(v[2]);
  while (now() < until) for (int i = 0; i < 200; i++) {
    Case k = cases[below((uint32_t)cases.size())]; if (k.in.size() > 20000 && below(10)) continue;
    switch (below(8)) {
      case 0: k.in.resize(below((uint32_t)k.in.size() + 1)); break;
      case 1: { const Case &o = cases[below((uint32_t)cases.size())]; uint32_t a = below((uint32_t)k.in.size() + 1), b = below((uint32_t)o.in.size() + 1); k.in.resize(a); k.in.insert(k.in.end(), o.in.begin() + b, o.in.end()); break; }
      case 2: case 3: k = framed(); break;
      default: change(k.in); }
    if (!below(8)) k.size = below(2) ? below(k.size + 1) : k.size + below(300);
    if (!k.size) k.size = 1;
    double a = now(); int r = check(k.in, k.size, k.list, true); a = now() - a; if (a > slowest) slowest = a; (r ? refused : taken)++; }
  printf("%ld taken, %ld refused, the slowest took %.3f s\n", taken, refused, slowest); return slowest > 5; }
#endif
