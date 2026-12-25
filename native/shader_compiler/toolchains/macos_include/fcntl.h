#pragma once
#include <base.h>
#define O_RDONLY 0
#define O_WRONLY 1
#define O_RDWR 2
LC_BEGIN
int open(const char*, int, ...); int fcntl(int, int, ...);
LC_END
