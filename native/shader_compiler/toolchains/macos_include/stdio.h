#pragma once
#include <base.h>
#include <stdarg.h>
typedef struct __sFILE FILE; typedef off_t fpos_t;
#define EOF (-1)
#define BUFSIZ 1024
#define SEEK_SET 0
#define SEEK_CUR 1
#define SEEK_END 2
#define _IOFBF 0
#define _IOLBF 1
#define _IONBF 2
#define FILENAME_MAX 1024
#define FOPEN_MAX 20
#define L_tmpnam 1024
#define TMP_MAX 308915776
LC_BEGIN
extern FILE *__stdinp, *__stdoutp, *__stderrp;
#define stdin __stdinp
#define stdout __stdoutp
#define stderr __stderrp
int fclose(FILE*), fflush(FILE*), feof(FILE*), ferror(FILE*), fgetc(FILE*), getc(FILE*), getchar(void), fputc(int, FILE*), putc(int, FILE*), putchar(int), fputs(const char*, FILE*), puts(const char*), ungetc(int, FILE*), fseek(FILE*, long, int), fseeko(FILE*, off_t, int), remove(const char*), rename(const char*, const char*), fgetpos(FILE*, fpos_t*), fsetpos(FILE*, const fpos_t*), setvbuf(FILE*, char*, int, size_t), fileno(FILE*);
void clearerr(FILE*), rewind(FILE*), setbuf(FILE*, char*), perror(const char*), flockfile(FILE*), funlockfile(FILE*); char *fgets(char*, int, FILE*); char *tmpnam(char*); FILE *fopen(const char*, const char*), *freopen(const char*, const char*, FILE*), *tmpfile(void), *fdopen(int, const char*); long ftell(FILE*); off_t ftello(FILE*);
size_t fread(void*, size_t, size_t, FILE*); size_t fwrite(const void*, size_t, size_t, FILE*);
int fprintf(FILE*, const char*, ...), printf(const char*, ...), sprintf(char*, const char*, ...), snprintf(char*, size_t, const char*, ...), fscanf(FILE*, const char*, ...), scanf(const char*, ...), sscanf(const char*, const char*, ...), asprintf(char**, const char*, ...);
int vfprintf(FILE*, const char*, va_list), vprintf(const char*, va_list), vsprintf(char*, const char*, va_list), vsnprintf(char*, size_t, const char*, va_list), vfscanf(FILE*, const char*, va_list), vscanf(const char*, va_list), vsscanf(const char*, const char*, va_list), vasprintf(char**, const char*, va_list);
LC_END
