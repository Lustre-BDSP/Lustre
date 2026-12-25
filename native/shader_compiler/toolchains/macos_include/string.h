#pragma once
#include <base.h>
LC_BEGIN
void *memcpy(void*, const void*, size_t), *memmove(void*, const void*, size_t), *memset(void*, int, size_t), *memchr(const void*, int, size_t); int memcmp(const void*, const void*, size_t);
char *strcat(char*, const char*), *strncat(char*, const char*, size_t), *strcpy(char*, const char*), *strncpy(char*, const char*, size_t), *strdup(const char*), *strtok(char*, const char*), *strtok_r(char*, const char*, char**), *strerror(int);
char *strchr(const char*, int), *strrchr(const char*, int), *strpbrk(const char*, const char*), *strstr(const char*, const char*);
int strcmp(const char*, const char*), strncmp(const char*, const char*, size_t), strcoll(const char*, const char*), strcasecmp(const char*, const char*), strerror_r(int, char*, size_t); size_t strlen(const char*), strnlen(const char*, size_t), strcspn(const char*, const char*), strspn(const char*, const char*), strxfrm(char*, const char*, size_t);
LC_END
