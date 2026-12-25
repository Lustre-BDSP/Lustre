#pragma once
#include <base.h>
typedef int sig_atomic_t;
#define SIGILL 4
#define SIGTRAP 5
#define SIGABRT 6
#define SIGFPE 8
#define SIGBUS 10
#define SIGSEGV 11
#define SIG_DFL ((void (*)(int))0)
#define SIG_IGN ((void (*)(int))1)
LC_BEGIN
void (*signal(int, void (*)(int)))(int); int raise(int);
LC_END
