// What an iPhone or iPad tells about a run of Lustre, and what stays of a run that ended by itself: Lustre-log.txt in the app's folder (the Files
// app shows it). It begins when the app is loaded, before Unity; the run before is kept as Lustre-log-before.txt. The rest of the lines
// come from PcPlatform.PcPhoneLog. A crash writes its signal, what the app last said about itself, and the calls that led to it.
#import <Foundation/Foundation.h>
#include <dispatch/dispatch.h>
#include <dlfcn.h>
#include <execinfo.h>
#include <fcntl.h>
#include <mach/mach.h>
#include <os/proc.h>
#include <pthread.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/utsname.h>
#include <time.h>
#include <unistd.h>

static int file = -1;
static char last[1024];                 // (the newest state line: PcPhoneLog renews it every second)
static atomic_int ending;
static const int signals[] = { SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP, SIGABRT, SIGSYS };
#define SIGNALS (int)(sizeof signals / sizeof *signals)
static struct sigaction before[SIGNALS], systems[SIGNALS];     // (what stood there last: Unity's; what stood there first: the system's)

static void put(const char *s) { if (file >= 0) { ssize_t n = write(file, s, strlen(s)); (void)n; } }

// (inside a signal handler nothing may take memory: numbers are written by hand)
static void number(unsigned long long v, unsigned base)
{
    char b[24]; int i = sizeof b; b[--i] = 0;
    do { b[--i] = "0123456789abcdef"[v % base]; v /= base; } while (v && i > 0);
    put(b + i);
}

static void calls(void)
{
    void *at[96]; int n = backtrace(at, 96);
    for (int i = 0; i < n; i++)
    {
        Dl_info d; put("  ");
        if (dladdr(at[i], &d) && d.dli_fname)
        {
            const char *name = strrchr(d.dli_fname, '/'); put(name ? name + 1 : d.dli_fname);
            put(" + 0x"); number((unsigned long long)at[i] - (unsigned long long)d.dli_fbase, 16);
            if (d.dli_sname) { put("  "); put(d.dli_sname); }
        }
        else { put("0x"); number((unsigned long long)at[i], 16); }
        put("\n");
    }
}

static void crashed(int which, siginfo_t *info, void *context)
{
    (void)context;
    int none = 0, i = 0;
    while (i < SIGNALS - 1 && signals[i] != which) i++;
    if (atomic_compare_exchange_strong(&ending, &none, 1))
    {
        put("\nCRASH: signal "); number((unsigned)which, 10); put(" at address 0x"); number((unsigned long long)info->si_addr, 16);
        put(pthread_main_np() ? ", main thread\n" : ", another thread\n"); put("last state: "); put(last); put("\n"); calls(); put("END OF THE CRASH\n");
        if (file >= 0) fsync(file);
    }
    // the system's own report too: as if this handler had not been there. If Unity's was set in between, it calls this one again: from then on the system's,
    // else the two would call each other for ever
    sigaction(which, none ? &systems[i] : &before[i], NULL);
    // what the program ran into comes again by itself when this returns, with its address: Unity's report and iOS's name it then (EXC_BAD_ACCESS; sent again it would be a signal
    // from nowhere). What was sent (abort, or without a reason of its own) and a wrong system call do not come again
    if (which == SIGABRT || which == SIGSYS || info->si_code <= 0 || info->si_code == SI_USER) raise(which);
}

static void thrown(NSException *e)
{
    put("\nCRASH: "); put(e.name.UTF8String ?: "?"); put(": "); put(e.reason.UTF8String ?: "?"); put("\n");
    for (NSString *line in e.callStackSymbols) { put("  "); put(line.UTF8String ?: "?"); put("\n"); }
}

/// Again after Unity has set its own.
void lustre_phone_watch(void)
{
    static int first = 1;
    struct sigaction a; memset(&a, 0, sizeof a); a.sa_sigaction = crashed; a.sa_flags = SA_SIGINFO | SA_ONSTACK; sigemptyset(&a.sa_mask);
    if (first) { static char room[65536]; stack_t s = { .ss_sp = room, .ss_size = sizeof room, .ss_flags = 0 }; sigaltstack(&s, NULL); void *x[2]; backtrace(x, 2); }
    for (int i = 0; i < SIGNALS; i++)
    {
        struct sigaction old;
        if (sigaction(signals[i], &a, &old) == 0 && (first || !(old.sa_flags & SA_SIGINFO) || old.sa_sigaction != crashed)) before[i] = old;
    }
    NSSetUncaughtExceptionHandler(thrown);
    if (first) memcpy(systems, before, sizeof systems);
    first = 0;
}

long long lustre_phone_memory(int what)     // 0 used now, 1 left before the system ends the app, 2 the most so far
{
    if (what == 1) return (long long)os_proc_available_memory();
    task_vm_info_data_t i; mach_msg_type_number_t n = TASK_VM_INFO_COUNT;
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&i, &n) != KERN_SUCCESS) return -1;
    return what == 0 ? (long long)i.phys_footprint : (long long)i.ledger_phys_footprint_peak;
}

int lustre_phone_heat(void) { return (int)NSProcessInfo.processInfo.thermalState; }       // 0 normal, 1 warm, 2 hot, 3 critical
int lustre_phone_saving(void) { return NSProcessInfo.processInfo.lowPowerModeEnabled ? 1 : 0; }

void lustre_phone_log(const char *line)
{
    if (file < 0 || !line) return;
    struct timespec t; struct tm l; char when[24]; clock_gettime(CLOCK_REALTIME, &t); localtime_r(&t.tv_sec, &l); size_t n = strftime(when, sizeof when, "%H:%M:%S", &l);
    int ms = (int)(t.tv_nsec / 1000000);
    when[n++] = '.'; when[n++] = (char)('0' + ms / 100); when[n++] = (char)('0' + ms / 10 % 10); when[n++] = (char)('0' + ms % 10); when[n++] = ' ';
    size_t length = strlen(line); char *whole = malloc(n + length + 2);         // (one write: lines of several threads stay whole)
    if (!whole) return;
    memcpy(whole, when, n); memcpy(whole + n, line, length); whole[n + length] = '\n'; whole[n + length + 1] = 0; put(whole); free(whole);
}

void lustre_phone_state(const char *line) { if (line) strlcpy(last, line, sizeof last); }

// iOS's calls for memory, on a thread of their own: they also come while the main thread is busy converting.
static void listen(void)
{
    static dispatch_source_t calls;
    calls = dispatch_source_create(DISPATCH_SOURCE_TYPE_MEMORYPRESSURE, 0, DISPATCH_MEMORYPRESSURE_WARN | DISPATCH_MEMORYPRESSURE_CRITICAL, dispatch_get_global_queue(QOS_CLASS_UTILITY, 0));
    if (!calls) return;
    dispatch_source_set_event_handler(calls, ^{
        char line[160];
        snprintf(line, sizeof line, "iOS ASKS FOR MEMORY%s: used %lld MB, left %lld MB", dispatch_source_get_data(calls) & DISPATCH_MEMORYPRESSURE_CRITICAL ? ", CRITICAL" : "",
                 lustre_phone_memory(0) >> 20, lustre_phone_memory(1) >> 20);
        lustre_phone_log(line);
    });
    dispatch_resume(calls);
}

__attribute__((constructor)) static void begin(void)
{
    @autoreleasepool
    {
        NSString *folder = NSSearchPathForDirectoriesInDomains(NSDocumentDirectory, NSUserDomainMask, YES).firstObject;
        if (!folder) return;
        NSString *path = [folder stringByAppendingPathComponent:@"Lustre-log.txt"], *old = [folder stringByAppendingPathComponent:@"Lustre-log-before.txt"];
        rename(path.fileSystemRepresentation, old.fileSystemRepresentation);
        file = open(path.fileSystemRepresentation, O_WRONLY | O_CREAT | O_APPEND | O_TRUNC, 0644);
        struct utsname u; uname(&u);
        lustre_phone_log([NSString stringWithFormat:@"Lustre %@ (%@) on %s, %@, %@", [NSBundle.mainBundle objectForInfoDictionaryKey:@"CFBundleShortVersionString"],
                          [NSBundle.mainBundle objectForInfoDictionaryKey:@"CFBundleVersion"], u.machine, NSProcessInfo.processInfo.operatingSystemVersionString, NSDate.date].UTF8String);
        lustre_phone_state("the app was loading, before Unity");
        lustre_phone_watch();
        listen();
    }
}
