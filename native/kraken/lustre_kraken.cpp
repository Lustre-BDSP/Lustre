// Copyright (c) 2026 LustreBot (Lustre)
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//
// Written from a description of the format alone (SPEC.md; the numbers in brackets below are its sections), without sight of any other decoder.
//
// How it is built:
//   block -> pieces -> segments (3); a segment is one list, or lists plus matches (5, 6).
//   Every function that can meet damaged data returns false for "refuse".
//   A list that is stored as it is is not copied but used where it lies ("Bytes" is a view). Everything else is unpacked into one store that is allocated
//   once per call. Both kinds of view have SLACK readable bytes behind them, so the inner loops may read a little too far without a check.
//   Bit streams are read with loads of 8 bytes that may reach outside their own area, but never outside the block. Bits taken from beyond the area do no
//   harm: what each stream has consumed is compared with the size of its area at the end.
#include "lustre_kraken.h"

#include <stddef.h>
#include <stdlib.h>
#include <string.h>

#if defined(__GNUC__) || defined(__clang__)
#define LK_INLINE inline __attribute__((always_inline))
#define LK_APART __attribute__((noinline))
#define LK_LIKELY(x) __builtin_expect(!!(x), 1)
#define LK_RARE(x) __builtin_expect(!!(x), 0)
#else
#define LK_INLINE inline
#define LK_APART
#define LK_LIKELY(x) (x)
#define LK_RARE(x) (x)
#ifdef _MSC_VER
#include <intrin.h>
#endif
#endif

namespace {

typedef uint8_t u8;
typedef uint16_t u16;
typedef uint32_t u32;
typedef uint64_t u64;
typedef int64_t i64;

const u32 PIECE = 262144, SEGMENT = 131072, HALF = 65536;
const u32 LARGEST_OUTPUT = 512u << 20;
const u32 LIST_WORK_PER_SEGMENT = 8u << 20;   // bytes all lists of one segment may make together (1)
const u32 DEEPEST_LIST = 16;
const u32 SLACK = 64;                         // readable bytes behind every view
const u32 TOO_FAR = 0xFFFFFFFFu;              // stands for a distance no block can have

// ---- Bytes and bits ------------------------------------------------------------------------------------------------------------------------------------------

LK_INLINE u16 load16(const u8 *p) { u16 v; memcpy(&v, p, 2); return v; }
LK_INLINE u64 load64(const u8 *p) { u64 v; memcpy(&v, p, 8); return v; }
LK_INLINE void store64(u8 *p, u64 v) { memcpy(p, &v, 8); }
LK_INLINE u32 le24(const u8 *p) { return p[0] | (u32)p[1] << 8 | (u32)p[2] << 16; }
LK_INLINE u32 be24(const u8 *p) { return p[2] | (u32)p[1] << 8 | (u32)p[0] << 16; }

LK_INLINE u64 swap64(u64 v) {
#if defined(__GNUC__) || defined(__clang__)
  return __builtin_bswap64(v);
#elif defined(_MSC_VER)
  return _byteswap_uint64(v);
#else
  v = (v & 0x00FF00FF00FF00FFull) << 8 | ((v >> 8) & 0x00FF00FF00FF00FFull);
  v = (v & 0x0000FFFF0000FFFFull) << 16 | ((v >> 16) & 0x0000FFFF0000FFFFull);
  return v << 32 | v >> 32;
#endif
}

// Zero bits above the highest 1 bit; v must not be 0.
LK_INLINE u32 zeros_above(u64 v) {
#if defined(__GNUC__) || defined(__clang__)
  return (u32)__builtin_clzll(v);
#else
  u32 n = 0;
  for (u32 step = 32; step; step >>= 1) if (!(v >> (64 - step))) { n += step; v <<= step; }
  return n;
#endif
}
LK_INLINE u32 log2_floor(u32 v) { return 63 - zeros_above(v); }
LK_INLINE int unzigzag(u32 u) { return (int)(u >> 1) ^ -(int)(u & 1); }

// All ones or 0. For choices the processor cannot foresee: they are made with `&`, because a jump that is guessed wrong costs more than the whole command.
// The empty assembler line hides from the compiler where the value comes from; without it, it makes a jump of it again.
LK_INLINE u32 when(bool yes) {
  u32 mask = 0u - (u32)yes;
#if defined(__GNUC__) || defined(__clang__)
  __asm__("" : "+r"(mask));
#endif
  return mask;
}

struct Bytes { const u8 *at; u32 count; };

// The whole input. Loads that would leave it get zeros for the bytes that are not there.
struct Block {
  const u8 *data; i64 length;
  // 8 bytes from `at` upwards, the first one lowest
  u64 up(i64 at) const {
    if (LK_LIKELY(at >= 0 && at + 8 <= length)) return load64(data + at);
    u64 v = 0;
    for (int i = 0; i < 8; i++) if (at + i >= 0 && at + i < length) v |= (u64)data[at + i] << (8 * i);
    return v;
  }
  // 8 bytes that end before `end`, the last one lowest: what a backward reader sees next
  u64 down(i64 end) const { return swap64(up(end - 8)); }
};

// High-first bits, read upwards; for tables. peek() has at least 57 good bits, highest first.
struct TableBits {
  const Block &block; i64 start; u64 position;   // (position counts bits)
  u64 peek() const { return swap64(block.up(start + (i64)(position >> 3))) << (position & 7); }
  u32 take(u32 bits) { u32 v = (u32)(peek() >> 1 >> (63 - bits)); position += bits; return v; }   // bits: 0 to 32
  // The number of zeros before the next 1. No valid table has more than 40: then false.
  bool unary(u32 &zeros) {
    u64 v = peek(); if (!(v >> 23)) return false;
    zeros = zeros_above(v); position += zeros + 1; return true;
  }
  i64 next_byte() const { return start + (i64)((position + 7) >> 3); }
};

// ---- Copying ------------------------------------------------------------------------------------------------------------------------------------------------

LK_INLINE void copy8(u8 *to, const u8 *from) { store64(to, load64(from)); }
LK_INLINE void copy16(u8 *to, const u8 *from) { u8 t[16]; memcpy(t, from, 16); memcpy(to, t, 16); }

// Eight sums modulo 256 in one word: the low 7 bits of each byte are added, the highest bit is put in without a carry.
LK_INLINE u64 add_bytes(u64 a, u64 b) {
  const u64 high = 0x8080808080808080ull;
  return ((a & ~high) + (b & ~high)) ^ ((a ^ b) & high);
}
LK_INLINE void add8(u8 *to, const u8 *literals, const u8 *base) { store64(to, add_bytes(load64(literals), load64(base))); }

// Where the output goes. `end` is the end of the caller's buffer: up to there more may be written than asked, because it is not filled yet.
struct Output { u8 *begin, *end; };

// Match of `count` bytes from `distance` (8 or more) back, which must be checked before.
LK_INLINE void copy_match(u8 *to, u32 distance, u32 count, const u8 *end) {
  const u8 *from = to - distance;
  if (LK_LIKELY((size_t)(end - to) >= (size_t)count + 16)) {
    u8 *stop = to + count;
    if (distance >= 16) do { copy16(to, from); to += 16; from += 16; } while (to < stop);
    else do { copy8(to, from); to += 8; from += 8; } while (to < stop);
  } else {
    for (; count >= 8; count -= 8, to += 8, from += 8) copy8(to, from);
    while (count--) *to++ = *from++;
  }
}

// `count` literals, which have SLACK bytes behind them. ADDED: each is added to the byte `distance` (8 or more) back.
template <bool ADDED>
LK_INLINE void copy_literals(u8 *to, const u8 *literals, u32 count, u32 distance, const u8 *end) {
  const u8 *base = to - distance;
  if (LK_LIKELY((size_t)(end - to) >= (size_t)count + 16)) {
    u8 *stop = to + count;
    if (ADDED) do { add8(to, literals, base); to += 8; literals += 8; base += 8; } while (to < stop);
    else do { copy16(to, literals); to += 16; literals += 16; } while (to < stop);
  } else if (ADDED) {
    for (; count >= 8; count -= 8, to += 8, literals += 8, base += 8) add8(to, literals, base);
    while (count--) *to++ = (u8)(*literals++ + *base++);
  } else memcpy(to, literals, count);
}

// ---- Codes (4.2, 4.3) ---------------------------------------------------------------------------------------------------------------------------------------

const u32 LONGEST_CODE = 11, CODE_SLOTS = 1u << LONGEST_CODE;

struct CodeLengths { u32 count; u8 symbol[256], length[256]; };   // in the order of the table

// The bits of every 11 bit number in reverse order: codes have their first bit at the top, the streams have it at the bottom.
struct Reversed {
  u16 of[CODE_SLOTS];
  constexpr Reversed() : of() { for (u32 i = 0; i < CODE_SLOTS; i++) for (u32 b = 0; b < LONGEST_CODE; b++) if (i >> b & 1) of[i] = (u16)(of[i] | 1u << (LONGEST_CODE - 1 - b)); }
};
constexpr Reversed reversed;

// slot: the next 11 bits, first bit lowest -> length in the low byte, symbol in the high byte
LK_APART bool build_codes(const CodeLengths &t, u16 *slot) {
  u32 of_length[LONGEST_CODE + 2] = {}, space = 0;
  for (u32 i = 0; i < t.count; i++) { of_length[t.length[i]]++; space += CODE_SLOTS >> t.length[i]; }
  if (space != CODE_SLOTS) return false;
  u32 place[LONGEST_CODE + 2]; place[1] = 0;
  for (u32 l = 1; l <= LONGEST_CODE; l++) place[l + 1] = place[l] + of_length[l];
  u8 by_length[256];
  for (u32 i = 0; i < t.count; i++) by_length[place[t.length[i]]++] = t.symbol[i];
  // The table for l bits is the one for l - 1 bits twice (the new bit is the highest of the index, and shorter codes do not look at it), plus the codes
  // of l bits. Those overwrite only slots no shorter code owns, and as the space is used up exactly, all slots are filled at the end.
  slot[0] = 0;
  const u8 *next = by_length;
  for (u32 l = 1, code = 0; l <= LONGEST_CODE; l++) {
    u32 half = 1u << (l - 1); memcpy(slot + half, slot, half * sizeof *slot); code <<= 1;
    for (u32 n = of_length[l]; n--; code++) slot[reversed.of[code] >> (LONGEST_CODE - l)] = (u16)(l | (u32)*next++ << 8);
  }
  return true;
}

// One low-first stream. `bits` holds the next bits at the bottom and a marker in the highest bit that sinks as bits are taken; so the number of bits taken
// since the load is the number of zeros above the marker, and nothing else has to be counted. `at`: where the loaded word lies.
const u64 MARKER = 1ull << 63;
struct Stream { u64 bits; i64 at; };

// After a refill at least 56 bits are there: 5 codes of 11 bits. A refill moves at most 7 bytes.
const u32 CODES_PER_REFILL = 5, REFILL_MOVES = 7;
LK_INLINE void refill_up(Stream &s, const u8 *data) { u32 n = zeros_above(s.bits); s.at += n >> 3; s.bits = (load64(data + s.at) | MARKER) >> (n & 7); }
LK_INLINE void refill_down(Stream &s, const u8 *data) { u32 n = zeros_above(s.bits); s.at -= n >> 3; s.bits = (swap64(load64(data + s.at - 8)) | MARKER) >> (n & 7); }
LK_INLINE void refill_up_checked(Stream &s, const Block &b) { u32 n = zeros_above(s.bits); s.at += n >> 3; s.bits = (b.up(s.at) | MARKER) >> (n & 7); }
LK_INLINE void refill_down_checked(Stream &s, const Block &b) { u32 n = zeros_above(s.bits); s.at -= n >> 3; s.bits = (b.down(s.at) | MARKER) >> (n & 7); }
LK_INLINE i64 bytes_touched(const Stream &s, i64 start) { i64 moved = s.at > start ? s.at - start : start - s.at; return moved + ((zeros_above(s.bits) + 7) >> 3); }

LK_INLINE void take_code(const u16 *slot, Stream &s, u8 *to) { u32 e = slot[s.bits & (CODE_SLOTS - 1)]; s.bits >>= e & 63; *to = (u8)(e >> 8); }

// Three streams that take turns (4.3). a and c go up, b goes down.
struct Group {
  Stream a, b, c; i64 a_start, a_end, end;
  u8 *to, *stop;

  bool open(const u8 *data, i64 from, i64 till, u8 *out, u32 symbols) {
    if (till - from < 2) return false;
    a_start = from + 2; a_end = a_start + load16(data + from); end = till;
    if (a_end > end) return false;
    a = {MARKER, a_start}; b = {MARKER, end}; c = {MARKER, a_end};
    to = out; stop = out + symbols; return true;
  }
  // How many rounds of 15 symbols are possible without a look at the ends: the loads must stay inside the block.
  i64 safe_rounds(i64 length) const {
    i64 rounds = (stop - to) / (3 * CODES_PER_REFILL), up = (length - 8 - (a.at > c.at ? a.at : c.at)) / REFILL_MOVES, down = (b.at - 8) / REFILL_MOVES;
    if (up < rounds) rounds = up;
    if (down < rounds) rounds = down;
    return rounds;
  }
  LK_INLINE void refill(const u8 *data) { refill_up(a, data); refill_down(b, data); refill_up(c, data); }
  LK_INLINE void three(const u16 *slot, u8 *out) { take_code(slot, a, out); take_code(slot, b, out + 1); take_code(slot, c, out + 2); }

  bool finish(const Block &block, const u16 *slot) {
    Group g = *this;   // (a copy the compiler can keep in registers)
    for (i64 rounds; (rounds = g.safe_rounds(block.length)) > 0;)
      for (; rounds; rounds--) { g.refill(block.data); g.three(slot, g.to); g.three(slot, g.to + 3); g.three(slot, g.to + 6); g.three(slot, g.to + 9); g.three(slot, g.to + 12); g.to += 15; }
    while (g.to < g.stop) {
      refill_up_checked(g.a, block); refill_down_checked(g.b, block); refill_up_checked(g.c, block);
      for (u32 i = 0; i < CODES_PER_REFILL && g.to < g.stop; i++) {
        take_code(slot, g.a, g.to++);
        if (g.to < g.stop) take_code(slot, g.b, g.to++);
        if (g.to < g.stop) take_code(slot, g.c, g.to++);
      }
    }
    return bytes_touched(g.a, a_start) == a_end - a_start && bytes_touched(g.b, end) + bytes_touched(g.c, a_end) == end - a_end;
  }
};

// Two groups side by side while both have work: six codes that do not wait for each other instead of three.
LK_APART void run_side_by_side(const Block &block, const u16 *slot, Group &first, Group &second) {
  Group g = first, h = second; const u8 *data = block.data;
  for (;;) {
    i64 rounds = g.safe_rounds(block.length), other = h.safe_rounds(block.length);
    if (other < rounds) rounds = other;
    if (rounds <= 0) break;
    for (; rounds; rounds--) {
      g.refill(data); h.refill(data);
      g.three(slot, g.to); h.three(slot, h.to); g.three(slot, g.to + 3); h.three(slot, h.to + 3); g.three(slot, g.to + 6); h.three(slot, h.to + 6);
      g.three(slot, g.to + 9); h.three(slot, h.to + 9); g.three(slot, g.to + 12); h.three(slot, h.to + 12); g.to += 15; h.to += 15;
    }
  }
  first = g; second = h;
}

// ---- Ranges of symbols (4.4) ----------------------------------------------------------------------------------------------------------------------------------

struct Ranges {
  u32 count; u8 unary[256];

  void read_count(TableBits &in, u32 symbols) {
    count = 0; if (symbols == 256) return;
    u32 values = 2 * (257 - symbols < symbols ? 257 - symbols : symbols), bits = log2_floor(values - 1) + 1, spare = (1u << bits) - values;
    u32 v = in.take(bits - 1);
    count = v < spare ? v : 2 * v + in.take(1) - spare;
  }
  bool read_unary(TableBits &in) {
    for (u32 i = 0; i < count; i++) { u32 z; if (!in.unary(z) || z > 8) return false; unary[i] = (u8)z; }
    return true;
  }
  // The values' own bits; gives the symbols in rising order.
  bool read_symbols(TableBits &in, u32 symbols, u8 *symbol) const {
    u32 next = 0, made = 0, i = 0;
    if (count & 1) { if (!gap(in, i++, next)) return false; }
    while (i < count) {
      u32 c = unary[i++], size = (1u << c) + in.take(c);
      if (size >= symbols - made || next + size > 256) return false;   // (at least one symbol stays for the last range)
      while (size--) symbol[made++] = (u8)next++;
      if (!gap(in, i++, next)) return false;
    }
    if (next + (symbols - made) > 256) return false;
    while (made < symbols) symbol[made++] = (u8)next++;
    return true;
  }
private:
  bool gap(TableBits &in, u32 i, u32 &next) const {
    u32 g = unary[i]; if (g > 7) return false;
    next += (2u << g) - 1 + in.take(g + 1); return next < 256;
  }
};

// ---- The three tables of code lengths (4.2) --------------------------------------------------------------------------------------------------------------------

bool read_plain_table(TableBits &in, CodeLengths &t) {
  t.count = in.take(8); if (!t.count) return false;
  if (t.count == 1) { t.symbol[0] = (u8)in.take(8); return true; }
  u32 width = in.take(3); if (width > 4) return false;
  bool seen[256] = {};
  for (u32 i = 0; i < t.count; i++) {
    u32 symbol = in.take(8), length = in.take(width) + 1;
    if (length > LONGEST_CODE || seen[symbol]) return false;
    seen[symbol] = true; t.symbol[i] = (u8)symbol; t.length[i] = (u8)length;
  }
  return true;
}

bool read_run_table(TableBits &in, CodeLengths &t) {
  u32 k = in.take(2), symbol = 0; bool used = in.take(1) != 0; int average = 32; t.count = 0;
  for (; symbol < 256; used = !used) {
    u32 z; if (!in.unary(z) || z > 7) return false;
    u32 size = (2u << z) - 1 + in.take(z + 1);
    if (symbol + size > 256) return false;
    if (!used) { symbol += size; continue; }
    while (size--) {
      if (!in.unary(z) || z > 40) return false;
      int length = unzigzag((z << k) + in.take(k)) + (average + 2) / 4;
      if (length < 1 || length > (int)LONGEST_CODE) return false;
      average = length + (3 * average + 2) / 4;
      t.symbol[t.count] = (u8)symbol++; t.length[t.count++] = (u8)length;
    }
  }
  return t.count >= 2;
}

bool read_range_table(TableBits &in, CodeLengths &t) {
  u32 k = in.take(2), n = in.take(8) + 1; t.count = n;
  Ranges ranges; ranges.read_count(in, n);
  u8 value[256];
  for (u32 i = 0; i < n; i++) { u32 z; if (!in.unary(z)) return false; value[i] = (u8)z; }
  if (!ranges.read_unary(in)) return false;
  int sum = 30;
  for (u32 i = 0; i < n; i++) {
    int step = unzigzag(((u32)value[i] << k) + in.take(k)), length = step + (sum >> 2) + 1;
    if (n > 1 && (length < 1 || length > (int)LONGEST_CODE)) return false;   // (the length of a single symbol has no meaning)
    t.length[i] = (u8)length; sum += step; if (n > 1 && sum < 0) return false;
  }
  return ranges.read_symbols(in, n, t.symbol);
}

// ---- States (4.5) -----------------------------------------------------------------------------------------------------------------------------------------------

struct StateSlot { u16 base; u8 bits, symbol; };
struct Weights { u32 log; u32 of[256]; };   // 0: the symbol is not used

bool read_weights_as_list(TableBits &in, Weights &w) {
  const u32 all = 1u << w.log; u32 others = in.take(3) + 1, width = in.take(4), weight = 0, sum = 0;
  if (!width || width > w.log) return false;
  while (others--) {
    u32 symbol = in.take(8); weight += in.take(width); sum += weight;
    if (!weight || sum >= all || w.of[symbol]) return false;
    w.of[symbol] = weight;
  }
  u32 symbol = in.take(8), rest = all - sum;
  if (rest < weight || rest < 2 || w.of[symbol]) return false;
  w.of[symbol] = rest; return true;
}

bool read_weights_as_ranges(TableBits &in, Weights &w) {
  const u32 all = 1u << w.log; u32 k = in.take(3), n = in.take(8) + 1; if (n < 2) return false;
  Ranges ranges; ranges.read_count(in, n);
  u8 width[256], symbol[256];
  for (u32 i = 0; i < n; i++) { u32 z; if (!in.unary(z) || k + z > 15) return false; width[i] = (u8)(k + z); }
  if (!ranges.read_unary(in) || !ranges.read_symbols(in, n, symbol)) return false;
  u32 sum = 0; int average = 6;
  for (u32 i = 0; i < n; i++) {
    int v = (int)((1u << width[i]) + in.take(width[i])) - (1 << k), h = average / 4;
    if (v <= 2 * h) v = h + unzigzag((u32)v);
    // (SPEC.md says the average follows the v from before this step; the games' lists only add up to 2^L with the value from after it: dev/weights.py)
    average += (v < 2 * h ? v : 2 * h) - h; sum += (u32)v + 1; if (sum > all) return false;
    w.of[symbol[i]] = (u32)v + 1;
  }
  return sum == all;
}

void build_states(const Weights &w, StateSlot *slot) {
  const u32 all = 1u << w.log; u32 single = 0;
  for (u32 s = 0; s < 256; s++) single += w.of[s] == 1;
  const u32 shared = all - single;
  u32 free_slot[4], last = shared;   // the next free slot of each of the four groups; the symbols of weight 1 behind them
  for (u32 g = 0, at = 0; g < 4; g++) { free_slot[g] = at; at += shared / 4 + (g < shared % 4); }
  for (u32 s = 0, place = 0; s < 256; s++) {
    u32 weight = w.of[s];
    if (weight == 1) slot[last++] = {0, (u8)w.log, (u8)s};
    if (weight < 2) continue;
    u32 x = weight;
    for (u32 g = 0; g < 4; g++) {
      u32 first = (g - place) & 3, count = first < weight ? (weight - first + 3) / 4 : 0;   // of the places from `place` on: those that go to group g
      for (; count; count--, x++) { u32 bits = w.log - log2_floor(x); slot[free_slot[g]++] = {(u16)((x << bits) - all), (u8)bits, (u8)s}; }
    }
    place += weight;
  }
}

LK_INLINE void take_state(const StateSlot *slot, u32 &state, Stream &s, u8 *to) {
  StateSlot e = slot[state]; *to = e.symbol; state = e.base + (u32)(s.bits & ((1u << e.bits) - 1)); s.bits >>= e.bits;
}

LK_APART bool unpack_states(const Block &block, i64 from, i64 end, u8 *to, u32 count) {
  if (end - from < 8 || count < 5) return false;
  TableBits in = {block, from, 0}; Weights w; memset(&w, 0, sizeof w);
  if (in.take(1)) return false;
  w.log = in.take(2) + 8;
  if (!(in.take(1) ? read_weights_as_ranges(in, w) : read_weights_as_list(in, w))) return false;
  i64 start = in.next_byte(); if (start > end) return false;
  StateSlot slot[1u << 11]; build_states(w, slot);

  Stream f = {MARKER, start}, b = {MARKER, end}; u32 state[5]; const u32 mask = (1u << w.log) - 1;
  refill_up_checked(f, block); refill_down_checked(b, block);
  for (u32 i = 0; i < 5; i++) { Stream &s = i & 1 ? b : f; state[i] = (u32)s.bits & mask; s.bits >>= w.log; }

  u32 left = count - 5, s0 = state[0], s1 = state[1], s2 = state[2], s3 = state[3], s4 = state[4];
  for (;;) {   // ten symbols take one refill of each stream
    i64 rounds = left / 10, up = (block.length - 8 - f.at) / REFILL_MOVES, down = (b.at - 8) / REFILL_MOVES;
    if (up < rounds) rounds = up;
    if (down < rounds) rounds = down;
    if (rounds <= 0) break;
    left -= (u32)rounds * 10;
    for (; rounds; rounds--, to += 10) {
      refill_up(f, block.data); refill_down(b, block.data);
      take_state(slot, s0, f, to); take_state(slot, s1, f, to + 1); take_state(slot, s2, f, to + 2); take_state(slot, s3, f, to + 3); take_state(slot, s4, f, to + 4);
      take_state(slot, s0, b, to + 5); take_state(slot, s1, b, to + 6); take_state(slot, s2, b, to + 7); take_state(slot, s3, b, to + 8); take_state(slot, s4, b, to + 9);
    }
  }
  state[0] = s0; state[1] = s1; state[2] = s2; state[3] = s3; state[4] = s4;
  for (u32 i = 0; i < left; i++) {
    if (i % 5 == 0) { refill_up_checked(f, block); refill_down_checked(b, block); }
    take_state(slot, state[i % 5], i % 10 < 5 ? f : b, to++);
  }
  if (bytes_touched(f, start) + bytes_touched(b, end) != end - start) return false;
  // the last five symbols are not looked up: they are the numbers the states end with
  for (u32 i = 0; i < 5; i++) { if (state[i] > 255) return false; to[i] = (u8)state[i]; }
  return true;
}

// ---- Runs (4.6) -------------------------------------------------------------------------------------------------------------------------------------------------

// Commands from the back of the area, literals and fill bytes from its front. The area has SLACK bytes behind it.
LK_APART bool unpack_runs(const u8 *front, const u8 *back, u8 *to, u32 count) {
  u8 *stop = to + count; u8 fill = 0;
  while (front < back) {
    u32 c = back[-1], literals, fills;
    if (c >= 48 || c == 0) { literals = 15 - (c & 15); fills = c >> 4; back--; }
    else if (c == 1) { back--; if (front == back) return false; fill = *front++; continue; }
    else {
      if (back - front < 2) return false;
      u32 v = c << 8 | back[-2]; back -= 2; literals = fills = 0;
      if (c >= 16) { literals = (v - 4096) & 63; fills = (v - 4096) >> 6; }
      else if (c >= 9) fills = (v - 2303) * 128;
      else literals = (v - 511) * 64;
    }
    if ((size_t)(back - front) < literals || (size_t)(stop - to) < literals + fills) return false;
    if ((size_t)(stop - to) >= literals + fills + 32) {   // the short ones, nearly all: fixed sizes, a little more than asked
      copy16(to, front); if (literals > 16) memcpy(to + 16, front + 16, literals - 16);
      to += literals; front += literals;
      memset(to, fill, 16); if (fills > 16) memset(to + 16, fill, fills - 16);
      to += fills;
    } else {
      memcpy(to, front, literals); to += literals; front += literals;
      memset(to, fill, fills); to += fills;
    }
  }
  return to == stop;
}

// ---- The decoder of one call ------------------------------------------------------------------------------------------------------------------------------------

struct ListHead { u32 kind, packed, made; i64 body; };

struct Decoder {
  Block block; Output out;
  u8 *store; size_t store_size, store_used;   // memory for unpacked lists, taken and given back like a stack
  u32 list_work;                              // what the lists of this segment may still make

  // Memory for `count` bytes with SLACK behind them, or null: then the data asks for more than any packer would (the store is made for the largest segment).
  u8 *room_for(size_t count) {
    size_t taken = (count + SLACK + 63) & ~(size_t)63;
    if (taken > store_size - store_used) return 0;
    u8 *p = store + store_used; store_used += taken; memset(p + count, 0, SLACK); return p;
  }

  bool read_head(i64 &at, i64 end, u32 most, ListHead &h);
  bool unpack(const ListHead &h, u8 *to, u32 depth);
  bool view(i64 &at, i64 end, u32 most, u32 depth, Bytes &list);
  bool unpack_codes(const ListHead &h, u8 *to);
  bool unpack_runs_list(const ListHead &h, u8 *to, u32 depth);
  bool unpack_row(const ListHead &h, i64 at, u32 lists, u8 *to, u32 depth);
  bool unpack_turns(const ListHead &h, i64 at, u32 sources, u8 *to, u32 depth);
  bool unpack_type6(i64 at, i64 end, u8 *to, u32 size, bool added);
  bool unpack_type10(i64 at, i64 end, u8 *to, u32 size, bool added);
  bool unpack_piece(i64 at, i64 end, u8 *to, u32 size, u32 type);
  bool unpack_block();
};

// The header (4.1) of the list at `at`; `at` then stands behind the whole list.
bool Decoder::read_head(i64 &at, i64 end, u32 most, ListHead &h) {
  i64 left = end - at; if (left < 2) return false;
  const u8 *p = block.data + at; bool brief = p[0] >> 7; h.kind = p[0] >> 4 & 7;
  u32 size;
  if (h.kind == 0) {
    if (brief) { size = 2; h.packed = (p[0] & 15u) << 8 | p[1]; }
    else { size = 3; if (left < 3 || (h.packed = be24(p)) >> 18) return false; }
    h.made = h.packed;
  } else if (h.kind > 5) return false;
  else if (brief) {
    size = 3; if (left < 3) return false;
    u32 v = be24(p); h.packed = v & 1023; h.made = h.packed + (v >> 10 & 1023) + 1;
  } else {
    size = 5; if (left < 5) return false;
    u64 v = (u64)be24(p) << 16 | (u32)p[3] << 8 | p[4]; h.packed = (u32)v & 0x3FFFF; h.made = ((u32)(v >> 18) & 0x3FFFF) + 1;
    if (h.made <= h.packed) return false;
  }
  if (h.packed > left - size || h.made > most || h.made > list_work) return false;
  list_work -= h.made; h.body = at + size; at = h.body + h.packed; return true;
}

// Writes exactly h.made bytes.
bool Decoder::unpack(const ListHead &h, u8 *to, u32 depth) {
  if (depth > DEEPEST_LIST) return false;
  const u8 *body = block.data + h.body;
  switch (h.kind) {
    case 0: if (h.made) memcpy(to, body, h.made); return true;
    case 1: return unpack_states(block, h.body, h.body + h.packed, to, h.made);
    case 3: return unpack_runs_list(h, to, depth);
    case 5: {
      if (h.packed < 6) return false;
      u32 n = body[0] & 127;
      if (body[0] >> 7) return unpack_turns(h, h.body + 1, n, to, depth);
      return unpack_row(h, h.body + 1, n, to, depth);
    }
    default: return unpack_codes(h, to);
  }
}

// The list at `at`, unpacked, with SLACK readable bytes behind it.
bool Decoder::view(i64 &at, i64 end, u32 most, u32 depth, Bytes &list) {
  ListHead h; if (!read_head(at, end, most, h)) return false;
  list.count = h.made;
  if (h.kind == 0 && block.length - at >= (i64)SLACK) { list.at = block.data + h.body; return depth <= DEEPEST_LIST; }
  u8 *to = room_for(h.made); if (!to) return false;
  list.at = to; return unpack(h, to, depth);
}

bool Decoder::unpack_codes(const ListHead &h, u8 *to) {
  TableBits in = {block, h.body, 0}; CodeLengths t; const i64 end = h.body + h.packed; bool good = false;
  switch (in.take(2)) { case 0: good = read_plain_table(in, t); break; case 1: good = read_run_table(in, t); break; case 2: good = read_range_table(in, t); break; }
  i64 at = in.next_byte(); if (!good || at > end) return false;
  if (t.count == 1) { memset(to, t.symbol[0], h.made); return at == end; }
  u16 slot[CODE_SLOTS]; if (!build_codes(t, slot)) return false;
  Group g;
  if (h.kind == 2) return g.open(block.data, at, end, to, h.made) && g.finish(block, slot);
  if (end - at < 3 || h.made < 2) return false;
  u32 first = le24(block.data + at), half = (h.made + 1) / 2; at += 3; if (first > end - at) return false;
  Group second;
  if (!g.open(block.data, at, at + first, to, half) || !second.open(block.data, at + first, end, to + half, h.made - half)) return false;
  run_side_by_side(block, slot, g, second);
  return g.finish(block, slot) && second.finish(block, slot);
}

bool Decoder::unpack_runs_list(const ListHead &h, u8 *to, u32 depth) {
  const u8 *body = block.data + h.body;
  if (!h.packed) return false;
  if (h.packed == 1) { memset(to, body[0], h.made); return true; }
  const size_t mark = store_used; i64 at = h.body, end = h.body + h.packed; Bytes area;
  if (!body[0] && block.length - end >= (i64)SLACK) area = {body + 1, h.packed - 1};
  else {
    // the first part unpacked, the rest behind it (a first byte of 0 is not taken over)
    ListHead first = {}; if (!body[0]) at++; else if (!read_head(at, end, SEGMENT * 2, first)) return false;
    u32 rest = (u32)(end - at); u8 *joined = room_for((size_t)first.made + rest); if (!joined) return false;
    if (body[0] && !unpack(first, joined, depth + 1)) return false;
    memcpy(joined + first.made, block.data + at, rest); area = {joined, first.made + rest};
  }
  bool good = unpack_runs(area.at, area.at + area.count, to, h.made);
  store_used = mark; return good;
}

// Several lists one after the other (4.7)
bool Decoder::unpack_row(const ListHead &h, i64 at, u32 lists, u8 *to, u32 depth) {
  if (lists < 2) return false;
  const i64 end = h.body + h.packed; u32 left = h.made;
  while (lists--) { ListHead one; if (!read_head(at, end, left, one) || !unpack(one, to, depth + 1)) return false; to += one.made; left -= one.made; }
  return at == end && !left;
}

// Several lists taken in turns (4.7)
bool Decoder::unpack_turns(const ListHead &h, i64 at, u32 sources, u8 *to, u32 depth) {
  if (!sources || sources > 63) return false;
  const size_t mark = store_used; const i64 end = h.body + h.packed; const u8 *data = block.data;
  Bytes source[64]; u32 left = h.made;
  for (u32 i = 1; i <= sources; i++) { if (!view(at, end, left, depth + 1, source[i])) return false; left -= source[i].count; }
  if (left || end - at < 2) return false;
  const u32 q = load16(data + at); at += 2; const bool combined = q >> 15; Bytes numbers, classes;
  if (!view(at, end, h.made + 1, depth + 1, numbers) || !numbers.count) return false;
  if (combined) classes = numbers;
  else if (!view(at, end, h.made + 1, depth + 1, classes) || classes.count != numbers.count - 1) return false;
  if (end - at != (i64)(q & 0x3FFF)) return false;

  u64 taken[2] = {0, 0};   // bits, by the forward and the backward reader
  u8 *stop = to + h.made;
  for (u32 i = 0; i < numbers.count; i++) {
    const bool last = i + 1 == numbers.count; u32 number = combined ? numbers.at[i] & 15 : numbers.at[i], length = 0;
    if (combined || !last) {
      u32 wide = combined ? numbers.at[i] >> 4 : classes.at[i]; if (wide > 16) return false;
      u64 &t = taken[i & 1]; i64 byte = (i64)(t >> 3); u64 bits = (i & 1 ? block.up(end - 8 - byte) : swap64(block.up(at + byte))) << (t & 7);
      length = (1u << wide) + (u32)(bits >> 1 >> (63 - wide)); t += wide;
    }
    if (last != (number == 0) || number > sources) return false;
    if (last) break;
    Bytes &s = source[number]; if (length > s.count) return false;   // (all sources together are as long as the output, so it cannot be passed either)
    copy_literals<false>(to, s.at, length, 0, stop); to += length; s.at += length; s.count -= length;
  }
  if ((i64)((taken[0] + 7) >> 3) + (i64)((taken[1] + 7) >> 3) != end - at) return false;
  store_used = mark; return to == stop;   // (then every source is used up)
}

// ---- Type 6 (5) -------------------------------------------------------------------------------------------------------------------------------------------------

// What a distance code stands for: distance = base + (own bits << shift)
struct DistanceCode { u32 base; u8 bits, shift; };
struct DistanceCodes {
  DistanceCode older[256], newer[256];
  constexpr DistanceCodes() : older(), newer() {
    for (u32 v = 0; v < 256; v++) {
      // from 253 on (and above 215 in the new form) nothing but a distance of 512 MB and more, or refuse
      if (v < 240) older[v] = {(16u << (v / 16 + 4)) + v % 16 - 248, (u8)(v / 16 + 4), 4};
      else if (v < 253) older[v] = {(4096u << (v - 236)) + 8322816, (u8)(v - 236 + 12), 0};
      else older[v] = {TOO_FAR, 0, 0};
      if (v < 216) newer[v] = {((8 + v % 8) << (v / 8)) - 8, (u8)(v / 8), 0};
      else newer[v] = {TOO_FAR, 0, 0};
    }
  }
};
constexpr DistanceCodes distance_codes;

// The bit area: high-first bits from both ends. The position is a plain count of bits, and every read loads its 8 bytes anew: so a read waits only for the
// sum of the widths before it, not for the bits themselves.
struct BitArea {
  const Block &block; i64 from, end; u64 up, down;
  u64 next_up() const { return swap64(block.up(from + (i64)(up >> 3))) << (up & 7); }
  u64 next_down() const { return block.up(end - 8 - (i64)(down >> 3)) << (down & 7); }   // (the last byte is the highest of the word: no swap)
  bool met() const { return (i64)((up + 7) >> 3) + (i64)((down + 7) >> 3) == end - from; }
};

LK_APART void read_distances(BitArea &area, const DistanceCode *codes, const u8 *code, u32 count, u32 *distance) {
  const u8 *data = area.block.data; u64 up = area.up, down = area.down; u32 i = 0;
  for (;;) {   // pairs, while both loads stay inside the block; a distance has at most 31 bits, so a pair moves each reader 4 bytes at most
    i64 at_up = area.from + (i64)(up >> 3), at_down = area.end - 8 - (i64)(down >> 3);
    i64 pairs = (count - i) / 2, a = (area.block.length - 8 - at_up) / 4, b = at_down / 4;
    if (a < pairs) pairs = a;
    if (b < pairs) pairs = b;
    if (pairs <= 0) break;
    const u8 *base_up = data + area.from, *base_down = data + area.end - 8;
    for (; pairs; pairs--, i += 2) {
      DistanceCode c = codes[code[i]], d = codes[code[i + 1]];
      u64 x = swap64(load64(base_up + (up >> 3))) << (up & 7), y = load64(base_down - (down >> 3)) << (down & 7);
      up += c.bits; down += d.bits;
      distance[i] = c.base + ((u32)(x >> 1 >> (63 - c.bits)) << c.shift);
      distance[i + 1] = d.base + ((u32)(y >> 1 >> (63 - d.bits)) << d.shift);
    }
  }
  area.up = up; area.down = down;
  for (; i < count; i++) {
    DistanceCode c = codes[code[i]]; u64 x = i & 1 ? area.next_down() : area.next_up(); (i & 1 ? area.down : area.up) += c.bits;
    distance[i] = c.base + ((u32)(x >> 1 >> (63 - c.bits)) << c.shift);
  }
}

// What one command adds to three sums: output bytes (without the lengths from the list) in bits 0-23, lengths from the list in 24-43, new distances in 44-63.
struct CommandSums {
  u64 of[256];
  constexpr CommandSums() : of() {
    for (u32 c = 0; c < 256; c++) {
      u32 literals = c & 3, j = c >> 2 & 15; u64 listed = (literals == 3) + (j == 15), fresh = c >= 192;
      of[c] = ((literals == 3 ? 0 : literals) + (j == 15 ? 14 : j + 2)) | listed << 24 | fresh << 44;
    }
  }
};
constexpr CommandSums command_sums;

struct Commands6 {
  const u8 *command, *command_end, *literals, *literals_end; const u32 *distance, *length;
  u8 *to; Output out;
};

// Summed up before: the commands use up all lengths and distances and stay inside the segment. All distances are 8 or more.
// Left to check are the literals (they may run out: the sum does not tell literals from matches), that no distance reaches before the output (REACH; not
// needed when all of them are shorter than what lies before the segment), and how close the end of the buffer is.
template <bool ADDED, bool REACH>
LK_APART bool run_type6(Commands6 &state, u32 &front) {
  const u8 *command = state.command, *const command_end = state.command_end, *literals = state.literals, *const literals_end = state.literals_end;
  const u32 *next = state.distance, *length = state.length;
  u8 *to = state.to, *const begin = state.out.begin, *const end = state.out.end; u32 r0 = 8, r1 = 8, r2 = 8;
  // Up to here a command without long lengths (8 literals, 16 bytes of match) can be copied in fixed sizes.
  u8 *const roomy_end = end - to > 32 ? end - 32 : to;
  for (; command < command_end; command++) {
    const u32 c = *command; const bool roomy = to < roomy_end;
    u32 count = c & 3; const u32 listed = when(count == 3); count ^= (count ^ *length) & listed; length += listed & 1;
    if (LK_LIKELY(count <= 8 && roomy)) { if (ADDED) add8(to, literals, to - r0); else copy8(to, literals); }
    else { if (count > (size_t)(literals_end - literals)) return false; copy_literals<ADDED>(to, literals, count, r0, end); }
    to += count; literals += count;
    if (LK_RARE(literals > literals_end)) return false;   // (8 bytes were read at most, that is what the SLACK is for)
    // The distance; the recent ones before it move back by one. Each step is the difference to the next one in the row, or 0 when the row was left before it.
    const u32 step1 = (r0 ^ r1) & when(c >= 64), step2 = (r1 ^ r2) & when(c >= 128), fresh = when(c >= 192), step3 = (r2 ^ *next) & fresh, d = r0 ^ step1 ^ step2 ^ step3;
    r2 ^= step2; r1 ^= step1; r0 = d; next += fresh & 1;
    if (REACH && LK_RARE(d > (size_t)(to - begin))) return false;
    u32 match = (c >> 2 & 15) + 2;
    if (LK_LIKELY(match < 17 && roomy && count <= 8)) { const u8 *from = to - d; copy8(to, from); copy8(to + 8, from + 8); }
    else { if (match == 17) match = *length++ + 14; copy_match(to, d, match, end); }
    to += match;
  }
  state.to = to; state.literals = literals; front = r0; return true;
}

bool Decoder::unpack_type6(i64 at, i64 end, u8 *to, u32 size, bool added) {
  if (end - at < 13) return false;
  const u8 *data = block.data; u32 left = size;
  if (to == out.begin) { copy8(to, data + at); at += 8; to += 8; left -= 8; }   // (a packed segment is smaller than its output, so there is room)
  if (data[at] >> 7) return false;
  Bytes literals, commands, codes, low = {}, lengths;
  if (!view(at, end, size, 1, literals) || !view(at, end, size / 2, 1, commands)) return false;   // (every command makes 2 bytes or more)
  if (end - at < 3) return false;
  u32 scale = 0;   // 0: the old distances
  if (data[at] >> 7) scale = data[at++] - 127u;
  if (!view(at, end, commands.count, 1, codes)) return false;
  if (scale > 1 && (!view(at, end, codes.count, 1, low) || low.count != codes.count)) return false;
  if (!view(at, end, size / 4, 1, lengths)) return false;

  // the bit area
  BitArea area = {block, at, end, 0, 0};
  u64 bits = area.next_down(); if (!(bits >> 54)) return false;   // (more than 9 zeros: more than 512)
  u32 zeros = zeros_above(bits), longs = (1u << zeros) + (u32)(bits << zeros << 1 >> 1 >> (63 - zeros)) - 1; area.down = 2 * zeros + 1;
  if (longs > 512) return false;
  u32 *distance = (u32 *)(void *)room_for((size_t)codes.count * 4), *length = (u32 *)(void *)room_for((size_t)lengths.count * 4); if (!distance || !length) return false;
  read_distances(area, scale ? distance_codes.newer : distance_codes.older, codes.at, codes.count, distance);
  if (scale > 1) {
    u64 seen = 0;
    for (u32 i = 0; i < codes.count; i++) { u64 d = (u64)distance[i] * scale + low.at[i]; seen |= d; distance[i] = (u32)d; }
    if (seen >> 32) return false;
  }
  u32 seen = 0, below = 0;
  for (u32 i = 0; i < codes.count; i++) { seen |= distance[i]; below |= distance[i] - 8; }
  if ((seen | below) >> 31) return false;   // below 8, or too far for any block

  u32 found = 0;
  for (u32 i = 0; i < lengths.count; i++) { u32 v = lengths.at[i]; found += v == 255; length[i] = v + 3; }
  if (found != longs) return false;
  for (u32 i = 0, n = 0; n < longs; i++) {
    if (lengths.at[i] != 255) continue;
    u64 x = n++ & 1 ? area.next_down() : area.next_up(); if (!(x >> 51)) return false;
    zeros = zeros_above(x); u32 wide = zeros + 6, value = (1u << wide) + (u32)(x << zeros << 1 >> (64 - wide)) - 64; (n & 1 ? area.up : area.down) += zeros + 1 + wide;
    length[i] = value + 258;
  }
  if (!area.met()) return false;

  // what the commands need, all together
  u64 sums = 0; u32 made = 0;
  for (u32 i = 0; i < commands.count; i++) sums += command_sums.of[commands.at[i]];
  for (u32 i = 0; i < lengths.count; i++) made += length[i];   // (at most 32768 * 258 and 512 * 2^19)
  if ((u32)(sums >> 24 & 0xFFFFF) != lengths.count || (u32)(sums >> 44) != codes.count) return false;
  made += (u32)sums & 0xFFFFFF; if (made > left) return false;

  Commands6 state = {commands.at, commands.at + commands.count, literals.at, literals.at + literals.count, distance, length, to, out}; u32 front = 8;
  const bool reach = seen > (size_t)(to - out.begin);
  if (!(added ? reach ? run_type6<true, true>(state, front) : run_type6<true, false>(state, front)
              : reach ? run_type6<false, true>(state, front) : run_type6<false, false>(state, front))) return false;
  const u32 rest = left - made; if ((size_t)(state.literals_end - state.literals) != rest) return false;
  if (added) copy_literals<true>(state.to, state.literals, rest, front, out.end); else copy_literals<false>(state.to, state.literals, rest, front, out.end);
  return true;
}

// ---- Type 10 (6) ------------------------------------------------------------------------------------------------------------------------------------------------

// What the commands of a segment take from, in both halves.
struct Sources10 { const u8 *literals, *literals_end, *near, *near_end, *lengths, *lengths_end; u32 last; };

LK_INLINE bool read_length(Sources10 &s, u32 &length) {
  if (s.lengths == s.lengths_end) return false;
  length = *s.lengths++;
  if (length > 251) { if (s.lengths_end - s.lengths < 2) return false; length += 4u * load16(s.lengths); s.lengths += 2; }
  return true;
}

// One half: from `to` to `half_end`; `half` is where it begins. Near distances are 8 or more, far places not beyond the beginning of the half.
// REACH: near distances may reach before the output, so this has to be checked.
template <bool ADDED, bool REACH>
LK_APART bool run_type10(Sources10 &sources, const u8 *command, const u8 *command_end, const u32 *far, const u32 *far_end, u8 *to, u8 *half, u8 *half_end, const Output &out) {
  Sources10 s = sources; u32 last = s.last;
  while (command < command_end) {
    // Short commands in groups. In a group nothing is checked against the ends, because it is so small that it cannot leave the buffer, nor the SLACK behind
    // literals and near distances. If it goes past one of the ends it is found after the group, or (output) when the half is closed.
    i64 group = command_end - command, room = (out.end - to - 32) >> 5, by_literals = (s.literals_end - s.literals + SLACK - 8) >> 3, by_near = ((s.near_end - s.near) >> 1) + SLACK / 2 - 2;
    if (room < group) group = room;
    if (by_literals < group) group = by_literals;
    if (by_near < group) group = by_near;
    bool single = group <= 0;
    for (; group > 0; group--) {
      u32 c = *command;
      if (LK_LIKELY(c >= 24)) {
        command++;
        if (ADDED) add8(to, s.literals, to - last); else copy8(to, s.literals);
        to += c & 7; s.literals += c & 7;
        const u32 fresh = when(c < 128); last ^= (last ^ load16(s.near)) & fresh; s.near += fresh & 2;
        if (REACH && LK_RARE(last > (size_t)(to - out.begin))) return false;
        copy8(to, to - last); copy8(to + 8, to + 8 - last); to += c >> 3 & 15;
      } else if (LK_LIKELY(c > 2)) {
        command++; if (far == far_end) return false;
        i64 d = (to - half) + (i64)*far++; if (d < 8) return false;
        last = (u32)d; const u8 *from = to - d; copy8(to, from); copy8(to + 8, from + 8); copy8(to + 16, from + 16); copy8(to + 24, from + 24); to += c + 5;
      } else { single = true; break; }
    }
    if (s.literals > s.literals_end || s.near > s.near_end || to > half_end) return false;
    if (!single) continue;

    // One command with all checks: a long one, or one near the end of the buffer.
    u32 c = *command++, literals = 0, match = 0; bool fresh = false, place = false;
    if (c >= 24) { literals = c & 7; match = c >> 3 & 15; fresh = !(c >> 7); }
    else if (c > 2) { match = c + 5; place = true; }
    else { if (!read_length(s, match)) return false; if (c == 0) { literals = match + 64; match = 0; } else if (c == 1) { match += 91; fresh = true; } else { match += 29; place = true; } }
    if (literals > (size_t)(s.literals_end - s.literals) || literals + match > (size_t)(half_end - to)) return false;
    copy_literals<ADDED>(to, s.literals, literals, last, out.end); to += literals; s.literals += literals;
    if (fresh) { if (s.near == s.near_end) return false; last = load16(s.near); s.near += 2; if (last > (size_t)(to - out.begin)) return false; }
    if (place) { if (far == far_end) return false; i64 d = (to - half) + (i64)*far++; if (d < 8) return false; last = (u32)d; }
    copy_match(to, last, match, out.end); to += match;
  }
  const u32 rest = (u32)(half_end - to);
  if (rest > (size_t)(s.literals_end - s.literals) || far != far_end) return false;
  copy_literals<ADDED>(to, s.literals, rest, last, out.end); s.literals += rest;
  s.last = last; sources = s; return true;
}

bool Decoder::unpack_type10(i64 at, i64 end, u8 *to, u32 size, bool added) {
  if (end - at < 10) return false;
  const u8 *data = block.data; u8 *const segment = to;
  if (to == out.begin) { copy8(to, data + at); at += 8; to += 8; }
  Bytes literals, commands; const u32 halves = size > HALF ? 2 : 1;
  if (!view(at, end, size, 1, literals) || !view(at, end, size, 1, commands)) return false;
  u32 split = commands.count;
  if (halves == 2) { if (end - at < 2 || (split = load16(data + at)) > commands.count) return false; at += 2; }

  // near distances, as pairs of bytes with SLACK behind them
  if (end - at < 2) return false;
  u32 near_count = load16(data + at); at += 2; const u8 *near;
  if (near_count == 65535) {
    Bytes high, low; if (!view(at, end, size / 2, 1, high) || !view(at, end, size / 2, 1, low) || high.count != low.count) return false;
    near_count = high.count; u8 *joined = room_for((size_t)near_count * 2); if (!joined) return false;
    for (u32 i = 0; i < near_count; i++) { joined[2 * i] = low.at[i]; joined[2 * i + 1] = high.at[i]; }
    near = joined;
  } else {
    if (end - at < 2 * (i64)near_count) return false;
    near = data + at; at += 2 * (i64)near_count;
    if (block.length - at < (i64)SLACK) { u8 *copy = room_for((size_t)near_count * 2); if (!copy) return false; memcpy(copy, near, (size_t)near_count * 2); near = copy; }
  }
  u32 below = 0; for (u32 i = 0; i < near_count; i++) below |= load16(near + 2 * i) < 8;
  if (below) return false;

  // far places
  if (end - at < 3) return false;
  u32 f = le24(data + at), far_count[2] = {f >> 12, f & 4095}; at += 3; u32 *far[2];
  for (u32 h = 0; h < 2; h++) if (far_count[h] == 4095) { if (end - at < 2) return false; far_count[h] = load16(data + at); at += 2; }
  if (halves == 1 && far_count[1]) return false;
  for (u32 h = 0; h < 2; h++) {
    if (far_count[h] > HALF / 8) return false;   // (each makes 8 bytes or more)
    const u32 before = (u32)(segment - out.begin) + h * HALF; const bool wide = before >= 0xBFFFFF;
    far[h] = (u32 *)(void *)room_for((size_t)far_count[h] * 4); if (!far[h]) return false;
    for (u32 i = 0; i < far_count[h]; i++) {
      if (end - at < 3) return false;
      u32 v = le24(data + at); at += 3;
      if (wide && v >= 0xC00000) { if (at == end) return false; v += (u32)data[at++] << 22; }
      if (v > before) return false;
      far[h][i] = v;
    }
  }

  Sources10 s = {literals.at, literals.at + literals.count, near, near + 2 * (size_t)near_count, data + at, data + end, 8};
  const u8 *command = commands.at, *const middle = command + split, *const command_end = command + commands.count;
  for (u32 h = 0; h < halves; h++) {
    u8 *half = segment + h * HALF, *half_end = h + 1 == halves ? segment + size : half + HALF; const u8 *stop = h + 1 == halves ? command_end : middle;
    const bool reach = half - out.begin < 65535;
    if (!(added ? reach ? run_type10<true, true>(s, command, stop, far[h], far[h] + far_count[h], to, half, half_end, out) : run_type10<true, false>(s, command, stop, far[h], far[h] + far_count[h], to, half, half_end, out)
                : reach ? run_type10<false, true>(s, command, stop, far[h], far[h] + far_count[h], to, half, half_end, out) : run_type10<false, false>(s, command, stop, far[h], far[h] + far_count[h], to, half, half_end, out))) return false;
    to = half_end; command = stop;
  }
  return s.literals == s.literals_end && s.near == s.near_end && s.lengths == s.lengths_end;
}

// ---- The frame (3) ----------------------------------------------------------------------------------------------------------------------------------------------

bool Decoder::unpack_piece(i64 at, i64 end, u8 *to, u32 size, u32 type) {
  const u8 *data = block.data;
  while (size) {
    const u32 part = size < SEGMENT ? size : SEGMENT; if (end - at < 4) return false;
    const u32 v = be24(data + at); store_used = 0; list_work = LIST_WORK_PER_SEGMENT;
    if (!(v >> 23)) { ListHead h; if (!read_head(at, end, part, h) || h.made != part || !unpack(h, to, 1)) return false; }
    else {
      const u32 packed = v & 0x7FFFF, mode = v >> 19 & 15; at += 3; if (packed > end - at) return false;
      if (packed < part) { if (mode > 1 || !(type == 6 ? unpack_type6(at, at + packed, to, part, mode == 0) : unpack_type10(at, at + packed, to, part, mode == 0))) return false; }
      else if (packed == part && !mode) memcpy(to, data + at, part);
      else return false;
      at += packed;
    }
    to += part; size -= part;
  }
  return at == end;
}

bool Decoder::unpack_block() {
  const u8 *data = block.data; i64 at = 0; const i64 end = block.length; u8 *to = out.begin;
  while (to < out.end) {
    const u32 size = out.end - to < (i64)PIECE ? (u32)(out.end - to) : PIECE;
    if (end - at < 2) return false;
    const u32 first = data[at], type = data[at + 1]; at += 2;
    if ((first & 63) != 12 || (type != 6 && type != 10)) return false;
    if (first & 64) { if (end - at < (i64)size) return false; memcpy(to, data + at, size); at += size; }
    else {
      if (end - at < 3) return false;
      const u32 v = be24(data + at), packed = (v & 0x3FFFF) + 1; at += 3;
      if (packed == PIECE) { if (v != 0x7FFFF || at == end) return false; memset(to, data[at++], size); }
      else {
        if (packed > size || packed > end - at) return false;
        if (packed == size) memcpy(to, data + at, size); else if (!unpack_piece(at, at + packed, to, size, type)) return false;
        at += packed;
      }
    }
    to += size;
  }
  return at == end;
}

// The store holds what the largest segment of `size` bytes needs at one time (type 6: literals 1, commands, codes and low parts 1/2 each, length codes 1/4,
// distances 2, lengths 1 times the segment; type 10: less), and one inner list of the largest size a header can name.
size_t store_for(u32 size) { return (size_t)6 * (size < SEGMENT ? size : SEGMENT) + PIECE + 4096; }

int32_t with_store(Decoder &d, u32 size) {
  d.store_size = store_for(size); d.store_used = 0; d.list_work = LIST_WORK_PER_SEGMENT;
  d.store = (u8 *)malloc(d.store_size); return d.store ? LUSTRE_KRAKEN_DONE : LUSTRE_KRAKEN_NO_MEMORY;
}

}  // namespace

extern "C" int32_t lustre_kraken(const uint8_t *block, uint32_t length, uint8_t *to, uint32_t size) {
  if (!block || !to || !size || size > LARGEST_OUTPUT) return LUSTRE_KRAKEN_REFUSED;
  Decoder d; d.block = {block, length}; d.out = {to, to + size};
  int32_t r = with_store(d, size); if (r) return r;
  r = d.unpack_block() ? LUSTRE_KRAKEN_DONE : LUSTRE_KRAKEN_REFUSED;
  free(d.store); return r;
}

extern "C" int32_t lustre_kraken_list(const uint8_t *from, uint32_t length, uint8_t *to, uint32_t room, uint32_t *used, uint32_t *made) {
  if (!from || !to || !used || !made) return LUSTRE_KRAKEN_REFUSED;
  Decoder d; d.block = {from, length}; d.out = {to, to + room};
  int32_t r = with_store(d, room); if (r) return r;
  i64 at = 0; ListHead h; r = d.read_head(at, length, room, h) && d.unpack(h, to, 1) ? LUSTRE_KRAKEN_DONE : LUSTRE_KRAKEN_REFUSED;
  if (!r) { *used = (uint32_t)at; *made = h.made; }
  free(d.store); return r;
}
