#pragma once
#include "../lustre_base.h"
LB
struct timespec { long tv_sec, tv_nsec; };
struct stat { int st_dev; mode_t st_mode; unsigned short st_nlink; uint64_t st_ino; uint32_t st_uid, st_gid; int st_rdev; struct timespec st_atimespec, st_mtimespec, st_ctimespec, st_birthtimespec;
    off_t st_size; long long st_blocks; int st_blksize; uint32_t st_flags, st_gen; int st_lspare; long long st_qspare[2]; };
int stat(const char *, struct stat *); int mkdir(const char *, mode_t);
LE
#define S_IFDIR 0040000
#define S_IRWXU 0000700
#define S_IRWXG 0000070
#define S_IRWXO 0000007
