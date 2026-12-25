#pragma once
#include "lustre_base.h"
LB
typedef struct lustre_FILE FILE; typedef long long fpos_t;
extern FILE *__stderrp, *__stdoutp;
#define stderr __stderrp
#define stdout __stdoutp
#define SEEK_SET 0
#define SEEK_CUR 1
#define SEEK_END 2
FILE *fopen(const char *, const char *); int fclose(FILE *); size_t fread(void *, size_t, size_t, FILE *); size_t fwrite(const void *, size_t, size_t, FILE *); int fseek(FILE *, long, int); long ftell(FILE *);
int fflush(FILE *); int fsetpos(FILE *, const fpos_t *); int fputs(const char *, FILE *); int fprintf(FILE *, const char *, ...); int printf(const char *, ...); int sprintf(char *, const char *, ...); int snprintf(char *, size_t, const char *, ...); int vsnprintf(char *, size_t, const char *, va_list);
LE
