#pragma once
#include <base.h>
typedef int nl_item;
#define CODESET 0
#define RADIXCHAR 50
LC_BEGIN
char *nl_langinfo(nl_item); char *nl_langinfo_l(nl_item, locale_t);
LC_END
