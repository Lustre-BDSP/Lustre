#pragma once
#include "lustre_base.h"
LB
#define LUSTRE_M(f) double f(double); float f##f(float);
LUSTRE_M(sin) LUSTRE_M(cos) LUSTRE_M(tan) LUSTRE_M(asin) LUSTRE_M(acos) LUSTRE_M(atan) LUSTRE_M(sqrt) LUSTRE_M(exp) LUSTRE_M(log) LUSTRE_M(log10) LUSTRE_M(floor) LUSTRE_M(ceil) LUSTRE_M(fabs)
double pow(double, double); float powf(float, float); double atan2(double, double); float atan2f(float, float); double fmod(double, double); float fmodf(float, float);
#undef LUSTRE_M
#define M_PI 3.14159265358979323846
LE
