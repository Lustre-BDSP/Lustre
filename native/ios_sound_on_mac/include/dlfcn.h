#pragma once
#include "lustre_base.h"
LB
void *dlopen(const char *, int); void *dlsym(void *, const char *); int dlclose(void *); char *dlerror(void);
typedef struct { const char *dli_fname; void *dli_fbase; const char *dli_sname; void *dli_saddr; } Dl_info; int dladdr(const void *, Dl_info *);
LE
#define RTLD_LAZY 1
#define RTLD_NOW 2
