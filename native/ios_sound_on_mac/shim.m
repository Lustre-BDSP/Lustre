// Lustre: what Wwise's iOS sound engine asks of iOS and a Mac does not have. Linked with the iOS libraries into one library for
// Apple-silicon Macs (build.py). Our own code, written without Apple's headers so that it compiles anywhere: hence the declarations.
//
//   AVAudioSession, UIDevice   small classes: always active, nothing else playing, no input, the Mac's own output
//   the constants              the names Apple documents; here they are only compared with each other
//   RemoteIO                   iOS's output unit. A Mac's default output unit does the same work under another number.
#include <stddef.h>
#include <stdint.h>
typedef signed char BOOL8;
typedef int32_t OSStatus;
typedef unsigned long NSUInteger;
typedef long NSInteger;

@class NSString, NSArray, NSError;
__attribute__((objc_root_class)) @interface NSObject { Class isa; }
+ (instancetype)alloc; - (instancetype)init; - (instancetype)retain;
@end
@interface NSString : NSObject
@end
@interface NSArray : NSObject
+ (instancetype)array;
@end

#define NAME(n) __attribute__((used)) NSString *const n = @#n
NAME(AVAudioSessionCategoryAmbient); NAME(AVAudioSessionCategoryPlayAndRecord); NAME(AVAudioSessionCategorySoloAmbient);
NAME(AVAudioSessionInterruptionNotification); NAME(AVAudioSessionInterruptionTypeKey); NAME(AVAudioSessionMediaServicesWereResetNotification);
NAME(AVAudioSessionModeDefault); NAME(AVAudioSessionModeGameChat); NAME(AVAudioSessionModeMeasurement); NAME(AVAudioSessionModeMoviePlayback);
NAME(AVAudioSessionModeVideoChat); NAME(AVAudioSessionModeVideoRecording); NAME(AVAudioSessionModeVoiceChat); NAME(AVAudioSessionOrientationFront);
NAME(AVAudioSessionPortBluetoothHFP); NAME(AVAudioSessionPortBuiltInMic); NAME(AVAudioSessionRouteChangeNotification); NAME(AVAudioSessionRouteChangeReasonKey);
NAME(AVAudioSessionSilenceSecondaryAudioHintNotification); NAME(AVAudioSessionSilenceSecondaryAudioHintTypeKey);
// Never posted on a Mac: a window game there keeps its sound in the background unless its own setting says otherwise.
NAME(UIApplicationDidBecomeActiveNotification); NAME(UIApplicationWillResignActiveNotification);

@interface AVAudioSessionRouteDescription : NSObject
@end
@implementation AVAudioSessionRouteDescription
- (NSArray *)inputs { return [NSArray array]; }
- (NSArray *)outputs { return [NSArray array]; }
@end

@interface AVAudioSession : NSObject
@end
@implementation AVAudioSession
+ (AVAudioSession *)sharedInstance { static AVAudioSession *one; if (!one) one = [[AVAudioSession alloc] init]; return one; }
- (BOOL8)setCategory:(NSString *)c withOptions:(NSUInteger)o error:(NSError **)e { return 1; }
- (BOOL8)setMode:(NSString *)m error:(NSError **)e { return 1; }
- (BOOL8)setActive:(BOOL8)a error:(NSError **)e { return 1; }
- (BOOL8)setActive:(BOOL8)a withOptions:(NSUInteger)o error:(NSError **)e { return 1; }
- (BOOL8)setPreferredSampleRate:(double)r error:(NSError **)e { return 1; }
- (BOOL8)setPreferredIOBufferDuration:(double)d error:(NSError **)e { return 1; }
- (BOOL8)setPreferredInput:(id)i error:(NSError **)e { return 1; }
- (BOOL8)setPreferredInputNumberOfChannels:(NSInteger)n error:(NSError **)e { return 1; }
- (BOOL8)setPreferredOutputNumberOfChannels:(NSInteger)n error:(NSError **)e { return 1; }
- (double)sampleRate { return 48000; }                       // (the output unit converts to what the device runs at)
- (NSInteger)maximumOutputNumberOfChannels { return 2; }
- (NSInteger)outputNumberOfChannels { return 2; }
- (BOOL8)isInputAvailable { return 0; }
- (NSArray *)availableInputs { return [NSArray array]; }
- (id)currentRoute { static id route; if (!route) route = [[AVAudioSessionRouteDescription alloc] init]; return route; }
- (BOOL8)isOtherAudioPlaying { return 0; }
- (BOOL8)secondaryAudioShouldBeSilencedHint { return 0; }
@end

@interface UIDevice : NSObject
@end
@implementation UIDevice
+ (UIDevice *)currentDevice { static UIDevice *one; if (!one) one = [[UIDevice alloc] init]; return one; }
- (NSString *)systemVersion { return @"15.0"; }              // (the iOS of macOS 12, the oldest macOS the player runs on)
@end

// ---- the output unit
typedef struct { uint32_t type, subType, manufacturer, flags, mask; } Description;
extern void *dlsym(void *, const char *);
#define NEXT ((void *)-1L)                                   /* RTLD_NEXT: the system's function, not the one here */
// What reaches the output, for the log (lustre_output): how often the system asked for sound, the loudest sample so far, and how far left and
// right were apart at most (0: the same on both sides, mono).
typedef struct { uint32_t count; struct { uint32_t channels, bytes; void *data; } of[8]; } Buffers;
typedef OSStatus (*Proc)(void *, uint32_t *, const void *, uint32_t, uint32_t, Buffers *);
typedef struct { Proc proc; void *context; } Render;
static Render engine;
static long asked, answered;
static float loudest, apart;
static uint32_t channels;
static double sampleRate;
static int samplesAreFloat;
static OSStatus started = -1, initialized = -1;
static OSStatus metered(void *none, uint32_t *flags, const void *time, uint32_t bus, uint32_t frames, Buffers *out)
{
    OSStatus result = engine.proc(engine.context, flags, time, bus, frames, out);
    asked++;
    if (result) return result;
    answered++;
    const void *left = out && out->count ? out->of[0].data : 0, *right = 0;       // two buffers, or one with the sides in turn
    uint32_t step = 1, pairs = 0, width = samplesAreFloat ? 4 : 2;
    if (left && out->count >= 2) { right = out->of[1].data; pairs = (out->of[0].bytes < out->of[1].bytes ? out->of[0].bytes : out->of[1].bytes) / width; }
    else if (left && out->of[0].channels >= 2) { step = out->of[0].channels; right = (const char *)left + width; pairs = out->of[0].bytes / width / step; }
    for (uint32_t i = 0; right && i < pairs; i++)
    {
        float d = samplesAreFloat ? ((const float *)left)[i * step] - ((const float *)right)[i * step]
                                  : (((const int16_t *)left)[i * step] - ((const int16_t *)right)[i * step]) / 32768.0f;
        if (d < 0) d = -d;
        if (d > apart) apart = d;
    }
    for (uint32_t b = 0; out && b < out->count && b < 8; b++)
        for (uint32_t i = 0, n = out->of[b].data ? out->of[b].bytes / (samplesAreFloat ? 4 : 2) : 0; i < n; i++)
        {
            float v = samplesAreFloat ? ((float *)out->of[b].data)[i] : ((int16_t *)out->of[b].data)[i] / 32768.0f;
            if (v < 0) v = -v;
            if (v > loudest) loudest = v;
        }
    return 0;
}
__attribute__((visibility("default"))) void lustre_output(long *numbers, float *peak, double *rate)
{
    numbers[0] = initialized; numbers[1] = started; numbers[2] = asked; numbers[3] = answered; numbers[4] = channels;
    peak[0] = loudest; peak[1] = apart; *rate = sampleRate;
}

enum { StreamFormat = 8, RenderCallback = 23 };
enum { RemoteIO = 'rioc', VoiceIO = 'vpio', DefaultOutput = 'def ', EnableIO = 2003 };

void *AudioComponentFindNext(void *after, const Description *wanted)
{
    static void *(*system)(void *, const Description *);
    if (!system) system = (void *(*)(void *, const Description *))dlsym(NEXT, "AudioComponentFindNext");
    if (!system) return NULL;
    Description d = *wanted;
    if (d.type == 'auou' && (d.subType == RemoteIO || d.subType == VoiceIO)) d.subType = DefaultOutput;
    return system(after, &d);
}

OSStatus AudioUnitSetProperty(void *unit, uint32_t property, uint32_t scope, uint32_t element, const void *data, uint32_t size)
{
    static OSStatus (*system)(void *, uint32_t, uint32_t, uint32_t, const void *, uint32_t);
    if (!system) system = (OSStatus (*)(void *, uint32_t, uint32_t, uint32_t, const void *, uint32_t))dlsym(NEXT, "AudioUnitSetProperty");
    if (!system) return -1;
    if (property == EnableIO) return 0;                      // (RemoteIO's switch for speaker and microphone: the default output only plays)
    if (property == StreamFormat && size >= 40) { sampleRate = *(const double *)data; samplesAreFloat = ((const uint32_t *)data)[3] & 1; channels = ((const uint32_t *)data)[7]; }
    Render own = { metered, NULL };
    if (property == RenderCallback && size == sizeof own && ((const Render *)data)->proc) { engine = *(const Render *)data; data = &own; }
    return system(unit, property, scope, element, data, size);
}

#define PASS(name, keep) OSStatus name(void *unit) { \
    static OSStatus (*system)(void *); if (!system) system = (OSStatus (*)(void *))dlsym(NEXT, #name); return keep = system ? system(unit) : -1; }
PASS(AudioUnitInitialize, initialized)
PASS(AudioOutputUnitStart, started)
