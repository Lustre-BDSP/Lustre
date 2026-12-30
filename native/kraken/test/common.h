// The test programs' shared parts: reading the lists of blocks, a checksum of what came out. Nothing here knows the compression.
#pragma once
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>
struct Block { uint32_t file, length; uint64_t at; uint32_t size, game; };                  // (one record of data/blocks.bin)
inline std::vector<uint8_t> whole(const std::string &path) {
  FILE *f = fopen(path.c_str(), "rb"); if (!f) { fprintf(stderr, "cannot read %s\n", path.c_str()); exit(2); }
  std::vector<uint8_t> d; uint8_t b[65536]; size_t n; while ((n = fread(b, 1, sizeof b, f)) > 0) d.insert(d.end(), b, b + n); fclose(f); return d; }
inline uint64_t sum(const uint8_t *p, size_t n) {                                          // (four lanes of 64-bit words; only to compare our own runs)
  uint64_t h[4] = {1, 2, 3, 4}, w; size_t i = 0;
  for (; i + 32 <= n; i += 32) for (int k = 0; k < 4; k++) { memcpy(&w, p + i + 8 * k, 8); h[k] = (h[k] ^ w) * 0x9E3779B97F4A7C15ull; h[k] ^= h[k] >> 29; }
  for (; i < n; i++) h[0] = (h[0] ^ p[i]) * 0x100000001B3ull;
  uint64_t r = n; for (uint64_t x : h) { r = (r ^ x) * 0xD6E8FEB86659FD93ull; r ^= r >> 32; } return r; }
// a test file: the text TEST1, then per case: uint32 name length, uint32 input length, uint32 output length, name, input, output. An output length of FFFFFFFF: has to be
// refused (the 4 bytes that follow the name then say which unpacked size to ask for)
struct Case { std::string name; std::vector<uint8_t> in, out; bool refuse = false; uint32_t size = 0; };
inline std::vector<Case> cases(const std::string &path) {
  auto d = whole(path); std::vector<Case> r; size_t p = 5; if (d.size() < 5 || memcmp(d.data(), "TEST1", 5)) { fprintf(stderr, "no test file: %s\n", path.c_str()); exit(2); }
  auto u = [&] { uint32_t v; memcpy(&v, &d[p], 4); p += 4; return v; };
  while (p < d.size()) { Case c; uint32_t a = u(), n = u(), o = u(); c.name.assign((char *)&d[p], a); p += a; c.refuse = o == 0xFFFFFFFFu; if (c.refuse) c.size = u(); else c.size = o;
    c.in.assign(d.begin() + p, d.begin() + p + n); p += n; if (!c.refuse) { c.out.assign(d.begin() + p, d.begin() + p + o); p += o; } r.push_back(std::move(c)); }
  return r; }
