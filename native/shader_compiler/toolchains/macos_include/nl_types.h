#pragma once
#include <base.h>
typedef void *nl_catd;
#define NL_CAT_LOCALE 1
LC_BEGIN
nl_catd catopen(const char*, int); char *catgets(nl_catd, int, int, const char*); int catclose(nl_catd);
LC_END
