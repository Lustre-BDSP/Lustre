/* Lustre: the few C declarations Wwise's integration needs from Apple's system headers, for building without an Apple SDK (build.py).
 * Our own text; sizes and values are the documented ABI of 64-bit ARM Apple systems. */
#pragma once
#include <stddef.h>
#include <stdint.h>
#include <stdarg.h>
#ifdef __cplusplus
#define LB extern "C" {
#define LE }
#define NOTHROW noexcept
#else
#define LB
#define LE
#define NOTHROW
#endif
typedef long ssize_t; typedef long long off_t; typedef long time_t; typedef int errno_t; typedef unsigned short mode_t; typedef int pid_t;
