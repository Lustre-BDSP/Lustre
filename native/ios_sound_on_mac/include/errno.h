#pragma once
#include "lustre_base.h"
LB
int *__error(void);
LE
#define errno (*__error())
#define EEXIST 17
