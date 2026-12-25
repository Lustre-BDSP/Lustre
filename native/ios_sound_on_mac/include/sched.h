#pragma once
#include "lustre_base.h"
LB
#define SCHED_OTHER 1
#define SCHED_FIFO 4
#define SCHED_RR 2
struct sched_param { int sched_priority; char opaque[4]; };
int sched_get_priority_min(int); int sched_get_priority_max(int);
LE
