// Lustre native options: prefer the current spelling while preserving existing launcher environments.
#pragma once
#include <cstdlib>

namespace lustre {
inline const char* environment(const char* current, const char* legacy) {
    // Presence is deliberate: an explicitly empty value still overrides the legacy spelling.
    if (const char* value = std::getenv(current))
        return value;
    return std::getenv(legacy);
}
}
