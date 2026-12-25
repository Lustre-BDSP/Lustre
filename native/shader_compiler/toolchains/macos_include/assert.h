#include <base.h>
#undef assert
#ifdef NDEBUG
#define assert(e) ((void)0)
#else
LC_BEGIN
__attribute__((noreturn)) void __assert_rtn(const char*, const char*, int, const char*);
LC_END
#define assert(e) ((e) ? (void)0 : __assert_rtn(__func__, __FILE__, __LINE__, #e))
#endif
