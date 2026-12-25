#pragma once
#include "../lustre_base.h"
LB
#ifndef __OBJC__
#define nil NULL
#endif
enum { noErr = 0 };
typedef unsigned char UInt8; typedef unsigned int UInt32; typedef int OSStatus; typedef unsigned char Boolean;
typedef long CFIndex; typedef struct { CFIndex location, length; } CFRange; typedef const struct __CFString *CFStringRef; typedef const struct __CFAllocator *CFAllocatorRef; typedef const void *CFTypeRef;
typedef enum { kCFStringEncodingUTF8 = 0x08000100, kCFStringEncodingUTF16LE = 0x14000100, kCFStringEncodingUTF32LE = 0x1c000100 } CFStringBuiltInEncodings;
CFStringRef CFStringCreateWithBytes(CFAllocatorRef, const UInt8 *, CFIndex, UInt32, Boolean); CFIndex CFStringGetLength(CFStringRef);
CFIndex CFStringGetBytes(CFStringRef, CFRange, UInt32, UInt8, Boolean, UInt8 *, CFIndex, CFIndex *); void CFRelease(CFTypeRef);
static inline CFRange CFRangeMake(CFIndex at, CFIndex length) { CFRange r = { at, length }; return r; }
LE
