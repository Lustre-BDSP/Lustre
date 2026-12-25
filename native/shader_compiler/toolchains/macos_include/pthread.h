#pragma once
#include <base.h>
#include <time.h>
#include <sched.h>
typedef struct _opaque_pthread_t *pthread_t; typedef unsigned long pthread_key_t;
typedef struct { long sig; char opaque[56]; } pthread_mutex_t; typedef struct { long sig; char opaque[40]; } pthread_cond_t; typedef struct { long sig; char opaque[8]; } pthread_once_t; typedef struct { long sig; char opaque[192]; } pthread_rwlock_t;
typedef struct { long sig; char opaque[56]; } pthread_attr_t; typedef struct { long sig; char opaque[8]; } pthread_mutexattr_t, pthread_condattr_t;
#define PTHREAD_MUTEX_INITIALIZER { 0x32AAABA7, { 0 } }
#define PTHREAD_COND_INITIALIZER { 0x3CB0B1BB, { 0 } }
#define PTHREAD_ONCE_INIT { 0x30B1BCBA, { 0 } }
#define PTHREAD_MUTEX_RECURSIVE 2
LC_BEGIN
int pthread_create(pthread_t*, const pthread_attr_t*, void *(*)(void*), void*), pthread_join(pthread_t, void**) __asm("_pthread_join"), pthread_detach(pthread_t), pthread_equal(pthread_t, pthread_t); pthread_t pthread_self(void);
int pthread_mutex_init(pthread_mutex_t*, const pthread_mutexattr_t*), pthread_mutex_destroy(pthread_mutex_t*), pthread_mutex_lock(pthread_mutex_t*), pthread_mutex_trylock(pthread_mutex_t*), pthread_mutex_unlock(pthread_mutex_t*), pthread_mutexattr_init(pthread_mutexattr_t*), pthread_mutexattr_settype(pthread_mutexattr_t*, int), pthread_mutexattr_destroy(pthread_mutexattr_t*);
int pthread_cond_init(pthread_cond_t*, const pthread_condattr_t*) __asm("_pthread_cond_init"), pthread_cond_destroy(pthread_cond_t*), pthread_cond_signal(pthread_cond_t*), pthread_cond_broadcast(pthread_cond_t*), pthread_cond_wait(pthread_cond_t*, pthread_mutex_t*) __asm("_pthread_cond_wait"), pthread_cond_timedwait(pthread_cond_t*, pthread_mutex_t*, const struct timespec*) __asm("_pthread_cond_timedwait");
int pthread_once(pthread_once_t*, void (*)(void)), pthread_key_create(pthread_key_t*, void (*)(void*)), pthread_key_delete(pthread_key_t), pthread_setspecific(pthread_key_t, const void*); void *pthread_getspecific(pthread_key_t);
LC_END
