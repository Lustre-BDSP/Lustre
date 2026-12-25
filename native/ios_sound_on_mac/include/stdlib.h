#pragma once
#include "lustre_base.h"
LB
void *malloc(size_t); void *calloc(size_t, size_t); void *realloc(void *, size_t); void free(void *); void abort(void); int atoi(const char *); double atof(const char *);
int posix_memalign(void **, size_t, size_t); size_t wcstombs(char *, const wchar_t *, size_t); size_t mbstowcs(wchar_t *, const char *, size_t); int abs(int); int rand(void);
LE
#define alloca(n) __builtin_alloca(n)
