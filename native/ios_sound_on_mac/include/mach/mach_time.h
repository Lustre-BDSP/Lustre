#pragma once
#include "../lustre_base.h"
LB
typedef int kern_return_t; typedef unsigned int mach_port_t; typedef mach_port_t task_t; typedef mach_port_t semaphore_t;
typedef struct { uint32_t numer, denom; } mach_timebase_info_data_t;
extern mach_port_t mach_task_self_;
#define mach_task_self() mach_task_self_
uint64_t mach_absolute_time(void); kern_return_t mach_timebase_info(mach_timebase_info_data_t *);
kern_return_t semaphore_create(task_t, semaphore_t *, int, int); kern_return_t semaphore_destroy(task_t, semaphore_t); kern_return_t semaphore_wait(semaphore_t); kern_return_t semaphore_signal(semaphore_t);
LE
#define SYNC_POLICY_FIFO 0
