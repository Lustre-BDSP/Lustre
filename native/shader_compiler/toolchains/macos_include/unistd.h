#pragma once
#include <base.h>
#define STDIN_FILENO 0
#define F_OK 0
#define X_OK 1
#define W_OK 2
#define R_OK 4
#define STDOUT_FILENO 1
#define STDERR_FILENO 2
LC_BEGIN
int isatty(int); int access(const char*, int); int close(int); ssize_t read(int, void*, size_t); ssize_t write(int, const void*, size_t); long sysconf(int); pid_t getpid(void); __attribute__((noreturn)) void _exit(int);
LC_END
