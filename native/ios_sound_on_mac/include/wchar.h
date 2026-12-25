#pragma once
#include "lustre_base.h"
#include "stdio.h"
LB
size_t wcslen(const wchar_t *); wchar_t *wcscpy(wchar_t *, const wchar_t *); wchar_t *wcsncpy(wchar_t *, const wchar_t *, size_t); wchar_t *wcsncat(wchar_t *, const wchar_t *, size_t); int wcscmp(const wchar_t *, const wchar_t *); int fputws(const wchar_t *, FILE *);
LE
