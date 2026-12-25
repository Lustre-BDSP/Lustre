#pragma once
#include <base.h>
#include <stdarg.h>
#include <locale.h>
#include <stdio.h>
#include <stdlib.h>
#include <time.h>
#include <wchar.h>
#include <wctype.h>
#include <ctype.h>
#include <string.h>
#define LC_COLLATE_MASK 1
#define LC_CTYPE_MASK 2
#define LC_MESSAGES_MASK 4
#define LC_MONETARY_MASK 8
#define LC_NUMERIC_MASK 16
#define LC_TIME_MASK 32
#define LC_ALL_MASK 63
#define LC_GLOBAL_LOCALE ((locale_t)-1)
LC_BEGIN
int ___mb_cur_max_l(locale_t);
#define MB_CUR_MAX_L(x) (___mb_cur_max_l(x))
locale_t newlocale(int, const char*, locale_t), uselocale(locale_t), duplocale(locale_t); int freelocale(locale_t); struct lconv *localeconv_l(locale_t);
int isalnum_l(int, locale_t), isalpha_l(int, locale_t), isblank_l(int, locale_t), iscntrl_l(int, locale_t), isdigit_l(int, locale_t), isgraph_l(int, locale_t), islower_l(int, locale_t), isprint_l(int, locale_t), ispunct_l(int, locale_t), isspace_l(int, locale_t), isupper_l(int, locale_t), isxdigit_l(int, locale_t), tolower_l(int, locale_t), toupper_l(int, locale_t);
int iswalnum_l(wint_t, locale_t), iswalpha_l(wint_t, locale_t), iswblank_l(wint_t, locale_t), iswcntrl_l(wint_t, locale_t), iswdigit_l(wint_t, locale_t), iswgraph_l(wint_t, locale_t), iswlower_l(wint_t, locale_t), iswprint_l(wint_t, locale_t), iswpunct_l(wint_t, locale_t), iswspace_l(wint_t, locale_t), iswupper_l(wint_t, locale_t), iswxdigit_l(wint_t, locale_t), iswctype_l(wint_t, wctype_t, locale_t); wint_t towlower_l(wint_t, locale_t), towupper_l(wint_t, locale_t); wctype_t wctype_l(const char*, locale_t);
int snprintf_l(char*, size_t, locale_t, const char*, ...), asprintf_l(char**, locale_t, const char*, ...), sscanf_l(const char*, locale_t, const char*, ...), vsnprintf_l(char*, size_t, locale_t, const char*, va_list), vasprintf_l(char**, locale_t, const char*, va_list), vsscanf_l(const char*, locale_t, const char*, va_list);
double strtod_l(const char*, char**, locale_t); float strtof_l(const char*, char**, locale_t); long double strtold_l(const char*, char**, locale_t); long long strtoll_l(const char*, char**, int, locale_t); unsigned long long strtoull_l(const char*, char**, int, locale_t);
int strcoll_l(const char*, const char*, locale_t), wcscoll_l(const wchar_t*, const wchar_t*, locale_t); size_t strxfrm_l(char*, const char*, size_t, locale_t), wcsxfrm_l(wchar_t*, const wchar_t*, size_t, locale_t), strftime_l(char*, size_t, const char*, const struct tm*, locale_t) __asm("_strftime_l");
wint_t btowc_l(int, locale_t); int wctob_l(wint_t, locale_t); size_t wcsnrtombs_l(char*, const wchar_t**, size_t, size_t, mbstate_t*, locale_t), mbsnrtowcs_l(wchar_t*, const char**, size_t, size_t, mbstate_t*, locale_t), wcrtomb_l(char*, wchar_t, mbstate_t*, locale_t), mbrtowc_l(wchar_t*, const char*, size_t, mbstate_t*, locale_t), mbrlen_l(const char*, size_t, mbstate_t*, locale_t), mbsrtowcs_l(wchar_t*, const char**, size_t, mbstate_t*, locale_t); int mbtowc_l(wchar_t*, const char*, size_t, locale_t);
LC_END
