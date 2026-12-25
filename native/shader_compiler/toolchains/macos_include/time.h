#pragma once
#include <base.h>
typedef long time_t; typedef unsigned long clock_t; struct timespec { time_t tv_sec; long tv_nsec; };
struct tm { int tm_sec, tm_min, tm_hour, tm_mday, tm_mon, tm_year, tm_wday, tm_yday, tm_isdst; long tm_gmtoff; char *tm_zone; };
typedef enum { CLOCK_REALTIME = 0, CLOCK_MONOTONIC = 6, CLOCK_MONOTONIC_RAW = 4, CLOCK_PROCESS_CPUTIME_ID = 12, CLOCK_THREAD_CPUTIME_ID = 16 } clockid_t;
#define CLOCK_REALTIME CLOCK_REALTIME
#define CLOCK_MONOTONIC CLOCK_MONOTONIC
#define CLOCKS_PER_SEC 1000000UL
#define TIME_UTC 1
LC_BEGIN
clock_t clock(void) __asm("_clock"); time_t time(time_t*); double difftime(time_t, time_t); time_t mktime(struct tm*) __asm("_mktime"); struct tm *gmtime(const time_t*), *localtime(const time_t*), *gmtime_r(const time_t*, struct tm*), *localtime_r(const time_t*, struct tm*); char *asctime(const struct tm*), *ctime(const time_t*); size_t strftime(char*, size_t, const char*, const struct tm*) __asm("_strftime"); int clock_gettime(clockid_t, struct timespec*); int nanosleep(const struct timespec*, struct timespec*); int timespec_get(struct timespec*, int);
LC_END
