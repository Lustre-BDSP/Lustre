#pragma once
typedef __SIZE_TYPE__ size_t;
typedef long ssize_t;
typedef long long off_t;
typedef int pid_t;
typedef unsigned uid_t;
typedef struct _xlocale *locale_t;
#ifdef __cplusplus
#define LC_BEGIN extern "C" {
#define LC_END }
#else
#define LC_BEGIN
#define LC_END
#endif
#ifndef NULL
#define NULL __null
#endif
