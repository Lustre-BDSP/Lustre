#pragma once
#include "../lustre_base.h"
LB
void *mmap(void *, size_t, int, int, int, off_t); int munmap(void *, size_t);
LE
#define PROT_READ 1
#define PROT_WRITE 2
#define MAP_PRIVATE 2
#define MAP_ANON 0x1000
#define MAP_FAILED ((void *)-1)
