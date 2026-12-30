// Copyright (c) 2026 LustreBot (Lustre)
// SPDX-License-Identifier: MIT
// The full licence text is at the top of lustre_kraken.cpp.
//
// Unpacks the compressed blocks found in the archives of Pokemon Scarlet/Violet, Legends: Arceus and Legends: Z-A.
// No state between calls, any number of threads at once, about 1 MB of memory per call, far below 256 KB of stack.
#pragma once
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif

enum {
  LUSTRE_KRAKEN_DONE = 0,       // exactly `size` bytes were written
  LUSTRE_KRAKEN_REFUSED = 1,    // the block is damaged or of an unknown kind; what is in `to` has no meaning
  LUSTRE_KRAKEN_NO_MEMORY = 2
};

// Unpacks one whole block of `length` bytes to exactly `size` bytes (1 to 512 MiB). Never reads or writes outside of the two buffers.
int32_t lustre_kraken(const uint8_t *block, uint32_t length, uint8_t *to, uint32_t size);

// For the tests: unpacks the one list that starts at `from`. *used = its bytes with its header, *made = the bytes that came out (at most `room`).
int32_t lustre_kraken_list(const uint8_t *from, uint32_t length, uint8_t *to, uint32_t room, uint32_t *used, uint32_t *made);

#ifdef __cplusplus
}
#endif
