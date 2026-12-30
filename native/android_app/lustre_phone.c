// What an Android phone tells about a run of Lustre, and what stays of a run that ended by itself: Lustre-log.txt in the app's folder. LustreApp
// opens it before Unity is loaded; the run before is kept as Lustre-log-before.txt. The rest of the lines come from PcPlatform.PcPhoneLog, through
// the same functions as on an iPhone (native/ios_app). A crash writes its signal, what the app last said about itself, and the calls that led to it.
#include <dlfcn.h>
#include <fcntl.h>
#include <jni.h>
#include <pthread.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/syscall.h>
#include <time.h>
#include <ucontext.h>
#include <unistd.h>
#include <unwind.h>

#define OUT __attribute__((visibility("default")))

static int file = -1;
static char last[1024];                 // (the newest state line: PcPhoneLog renews it every second)
static atomic_int ending;
static atomic_int heat, saving;         // (LustreApp is told by the system when they change)
static const int signals[] = { SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP, SIGABRT, SIGSYS };
#define SIGNALS (int)(sizeof signals / sizeof *signals)
static struct sigaction before[SIGNALS], systems[SIGNALS];     // (what stood there last: Unity's; what stood there first: the system's)
static pid_t starter;

static void put(const char *s) { if (file >= 0) { ssize_t n = write(file, s, strlen(s)); (void)n; } }

// (inside a signal handler nothing may take memory: numbers are written by hand)
static void number(unsigned long long v, unsigned base)
{
    char b[24]; int i = sizeof b; b[--i] = 0;
    do { b[--i] = "0123456789abcdef"[v % base]; v /= base; } while (v && i > 0);
    put(b + i);
}

static void place(unsigned long long at)
{
    Dl_info d; put("  ");
    if (dladdr((void *)at, &d) && d.dli_fname)
    {
        const char *name = strrchr(d.dli_fname, '/'); put(name ? name + 1 : d.dli_fname);
        put(" + 0x"); number(at - (unsigned long long)d.dli_fbase, 16);
        if (d.dli_sname) { put("  "); put(d.dli_sname); }
    }
    else { put("0x"); number(at, 16); }
    put("\n");
}

static _Unwind_Reason_Code step(struct _Unwind_Context *c, void *count)
{
    unsigned long long at = _Unwind_GetIP(c);
    if (at) place(at);
    return ++*(int *)count < 96 ? _URC_NO_REASON : _URC_END_OF_STACK;
}

static void crashed(int which, siginfo_t *info, void *context)
{
    int none = 0, i = 0, count = 0;
    while (i < SIGNALS - 1 && signals[i] != which) i++;
    if (atomic_compare_exchange_strong(&ending, &none, 1))
    {
        put("\nCRASH: signal "); number((unsigned)which, 10); put(" at address 0x"); number((unsigned long long)info->si_addr, 16);
        put(gettid() == starter ? ", main thread\n" : ", another thread\n"); put("last state: "); put(last); put("\n");
#if defined(__aarch64__)
        // the place itself first: the walk below can stop at once when the program ran into nothing
        ucontext_t *u = context; put(" at"); place(u->uc_mcontext.pc); put(" from"); place(u->uc_mcontext.regs[30]);
#else
        (void)context;
#endif
        _Unwind_Backtrace(step, &count); put("END OF THE CRASH\n");
        if (file >= 0) fsync(file);
    }
    // the system's own report too: as if this handler had not been there. Unity's comes next, and it calls the one it found when it was set, which is this one again:
    // from then on the system's, else the two would call each other for ever and the app would stand still instead of ending
    sigaction(which, none ? &systems[i] : &before[i], NULL);
    // what the program ran into comes again by itself when this returns. A signal that was sent does not, and neither does a system call Android forbids (SIGSYS): that one goes on
    // as if it had been made. Sent again with what was told about it, as Android's own handler does: its report names the call and the sender
    if ((info->si_code <= 0 || which == SIGSYS) && syscall(SYS_rt_tgsigqueueinfo, getpid(), gettid(), which, info) != 0) raise(which);
}

/// Again after Unity has set its own.
OUT void lustre_phone_watch(void)
{
    static int first = 1;
    struct sigaction a; memset(&a, 0, sizeof a); a.sa_sigaction = crashed; a.sa_flags = SA_SIGINFO | SA_ONSTACK; sigemptyset(&a.sa_mask);
    for (int i = 0; i < SIGNALS; i++)
    {
        struct sigaction old;
        if (sigaction(signals[i], &a, &old) == 0 && (first || !(old.sa_flags & SA_SIGINFO) || old.sa_sigaction != crashed)) before[i] = old;
    }
    if (first) memcpy(systems, before, sizeof systems);
    first = 0;
}

static long long field(const char *path, const char *name)     // a "Name:   123 kB" line, in bytes
{
    char b[8192]; int f = open(path, O_RDONLY | O_CLOEXEC); if (f < 0) return -1;
    ssize_t n = read(f, b, sizeof b - 1); close(f); if (n <= 0) return -1;
    b[n] = 0;
    for (char *p = b; p; p = strchr(p, '\n'), p = p ? p + 1 : NULL)
        if (!strncmp(p, name, strlen(name)) && p[strlen(name)] == ':') return atoll(p + strlen(name) + 1) * 1024;
    return -1;
}

// 0 used now, 1 left on the phone, 2 the most so far. Without what the graphics driver holds: no app can read that about itself quickly.
OUT long long lustre_phone_memory(int what)
{
    static atomic_llong most;
    if (what == 1) return field("/proc/meminfo", "MemAvailable");
    if (what == 2) return atomic_load(&most);
    long long now = field("/proc/self/status", "VmRSS"), out = field("/proc/self/status", "VmSwap");
    if (now < 0) return -1;
    if (out > 0) now += out;
    long long peak = atomic_load(&most);
    while (now > peak && !atomic_compare_exchange_weak(&most, &peak, now)) { }
    return now;
}

OUT int lustre_phone_heat(void) { return atomic_load(&heat); }              // 0 normal, 1 warm, 2 hot, 3 critical
OUT int lustre_phone_saving(void) { return atomic_load(&saving); }

OUT void lustre_phone_log(const char *line)
{
    if (file < 0 || !line) return;
    struct timespec t; struct tm l; char when[24]; clock_gettime(CLOCK_REALTIME, &t); localtime_r(&t.tv_sec, &l); size_t n = strftime(when, sizeof when, "%H:%M:%S", &l);
    int ms = (int)(t.tv_nsec / 1000000);
    when[n++] = '.'; when[n++] = (char)('0' + ms / 100); when[n++] = (char)('0' + ms / 10 % 10); when[n++] = (char)('0' + ms % 10); when[n++] = ' ';
    size_t length = strlen(line); char *whole = malloc(n + length + 2);         // (one write: lines of several threads stay whole)
    if (!whole) return;
    memcpy(whole, when, n); memcpy(whole + n, line, length); whole[n + length] = '\n'; whole[n + length + 1] = 0; put(whole); free(whole);
}

OUT void lustre_phone_state(const char *line) { if (line) strlcpy(last, line, sizeof last); }

OUT JNIEXPORT void JNICALL Java_org_lustre_app_LustreApp_begin(JNIEnv *env, jclass c, jstring folder)
{
    (void)c;
    const char *f = (*env)->GetStringUTFChars(env, folder, NULL); char path[1024], old[1024];
    if (!f) return;
    snprintf(path, sizeof path, "%s/Lustre-log.txt", f); snprintf(old, sizeof old, "%s/Lustre-log-before.txt", f); (*env)->ReleaseStringUTFChars(env, folder, f);
    rename(path, old);
    file = open(path, O_WRONLY | O_CREAT | O_APPEND | O_TRUNC | O_CLOEXEC, 0644);
    starter = gettid();
    lustre_phone_state("the app was loading, before Unity");
    lustre_phone_watch();
}

OUT JNIEXPORT void JNICALL Java_org_lustre_app_LustreApp_log(JNIEnv *env, jclass c, jstring line)
{
    (void)c;
    const char *s = (*env)->GetStringUTFChars(env, line, NULL);
    if (s) { lustre_phone_log(s); (*env)->ReleaseStringUTFChars(env, line, s); }
}

OUT JNIEXPORT void JNICALL Java_org_lustre_app_LustreApp_told(JNIEnv *env, jclass c, jint h, jboolean s) { (void)env; (void)c; atomic_store(&heat, h); atomic_store(&saving, s ? 1 : 0); }
