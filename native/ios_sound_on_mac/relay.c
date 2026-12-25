/* Lustre: the library a Mac player's Wwise integration opens (libAkSoundEngine.dylib). It opens the real sound library beside it
 * (libLustreSound.dylib: build.py) and passes every call on. Where that fails - it does not load, a function is missing, sound is
 * switched off - the call goes to the silent stand-in (native/silent_sound) in this library, so the game runs, without sound.
 *
 * no-sound.txt in the Lustre folder (~/Library/Application Support/Lustre, wherever the app lies) switches sound off. A start that ends
 * while sound was starting leaves sound-starting.txt there; the next start turns it into no-sound.txt and runs silent.
 *
 * build.py adds: lustre_names[], lustre_slots[] (first the silent functions) and one jump per function. */
#include <stddef.h>
extern void *dlopen(const char *, int); extern void *dlsym(void *, const char *); extern char *dlerror(void);
typedef struct { const char *file; void *base; const char *symbol; void *address; } Info; extern int dladdr(const void *, Info *);
typedef struct FILE FILE; extern FILE *fopen(const char *, const char *); extern int fputs(const char *, FILE *), fclose(FILE *), unlink(const char *), rename(const char *, const char *);
extern int snprintf(char *, size_t, const char *, ...); extern char *strrchr(const char *, int); extern size_t strlen(const char *); extern char *getenv(const char *); extern int mkdir(const char *, unsigned short);
#define API __attribute__((visibility("default")))
extern const char *const lustre_names[]; extern void *lustre_slots[]; extern const int lustre_count;

static char state[1200] = "silent: not started", starting[1100];
API const char *lustre_sound_state(void) { return state; }
/* the game has run for a while with sound: this start did not fail */
API void lustre_sound_settled(void) { if (starting[0]) { unlink(starting); starting[0] = 0; } }

/* ---- the steps of the sound's start and what each answered, for the player's log (lustre_sound_log: new text since `from`) */
static char steps[16384]; static int written, events, banks;
API const char *lustre_sound_log(int from) { return from >= 0 && from < written ? steps + from : ""; }
static void step(const char *what, const char *detail, long result)
{
    int room = (int)sizeof steps - written;
    if (room < 400) return;
    int n = snprintf(steps + written, room, "%s%s%.250s: %ld%s\n", what, detail ? " " : "", detail ? detail : "", result, result == 1 ? " (ok)" : "");
    if (n > 0) written += n;
}
/* C#'s text to UTF-8; how many characters are not plain ASCII */
static int utf8(const unsigned short *in, char *out, int room)
{
    int other = 0, n = 0;
    for (; in && *in && n < room - 5; in++)
    {
        unsigned c = *in;
        if (c >= 0xD800 && c < 0xDC00 && in[1] >= 0xDC00 && in[1] < 0xE000) c = 0x10000 + ((c - 0xD800) << 10) + (*++in - 0xDC00);
        if (c < 0x80) { out[n++] = (char)c; continue; }
        other++;
        if (c < 0x800) out[n++] = (char)(0xC0 | c >> 6);
        else
        {
            if (c < 0x10000) out[n++] = (char)(0xE0 | c >> 12);
            else { out[n++] = (char)(0xF0 | c >> 18); out[n++] = (char)(0x80 | (c >> 12 & 63)); }
            out[n++] = (char)(0x80 | (c >> 6 & 63));
        }
        out[n++] = (char)(0x80 | (c & 63));
    }
    out[n] = 0;
    return other;
}
typedef long (*Any)(long, long, long, long, long, long, long, long);
static int (*add_path)(const char *), (*load_package)(const char *, unsigned *);
static char text[2048];
#define ARGS long a, long b, long c, long d, long e, long f, long g, long h
#define PASSED a, b, c, d, e, f, g, h
#define WATCH(name, body) static Any real_##name; static long name(ARGS) { long r; body; return r; }
#define PLAIN(name) WATCH(name, r = (int)real_##name(PASSED); step(#name, NULL, r))
PLAIN(Init) PLAIN(InitSpatialAudio)
WATCH(Term, r = real_Term(PASSED); step("Term", NULL, 1))
/* Wwise remembers the path before it looks whether the folder is there, and the game's sounds come from paths added later: a folder that is
 * not there (yet) must not end the sound */
WATCH(SetBasePath, r = utf8((void *)a, text, sizeof text) ? add_path(text) : (int)real_SetBasePath(PASSED); step("SetBasePath", text, r); r = 1)
WATCH(AddBasePath, r = utf8((void *)a, text, sizeof text) ? add_path(text) : (int)real_AddBasePath(PASSED); step("AddBasePath", text, r))
WATCH(LoadFilePackage, r = utf8((void *)a, text, sizeof text) ? load_package(text, (unsigned *)b) : (int)real_LoadFilePackage(PASSED); step("LoadFilePackage", text, r))
#define BANK(name, named) WATCH(name, r = (int)real_##name(PASSED); if (r != 1 || banks < 12) { \
    if (named) utf8((void *)a, text, sizeof text); else snprintf(text, sizeof text, "%lu", (unsigned long)(unsigned)a); if (r == 1) banks++; step("bank", text, r); })
BANK(LoadBank__SWIG_0, 1) BANK(LoadBank__SWIG_2, 0) BANK(LoadBank__SWIG_3, 1) BANK(LoadBank__SWIG_5, 0)
#define EVENT(name, named) WATCH(name, r = (long)(unsigned)real_##name(PASSED); if (events < 12) { \
    if (named) utf8((void *)a, text, sizeof text); else snprintf(text, sizeof text, "%lu", (unsigned long)(unsigned)a); events++; step(r ? "event plays" : "event does NOT play", text, r); })
EVENT(PostEvent__SWIG_0, 0) EVENT(PostEvent__SWIG_1, 0) EVENT(PostEvent__SWIG_2, 0) EVENT(PostEvent__SWIG_3, 0)
EVENT(PostEvent__SWIG_4, 1) EVENT(PostEvent__SWIG_5, 1) EVENT(PostEvent__SWIG_6, 1) EVENT(PostEvent__SWIG_7, 1)
#define ONE(name) { "CSharp_" #name, (void *)name, (void **)&real_##name }
static const struct { const char *name; void *watch; void **real; } watched[] = { ONE(Init), ONE(InitSpatialAudio), ONE(Term), ONE(SetBasePath), ONE(AddBasePath),
    ONE(LoadFilePackage), ONE(LoadBank__SWIG_0), ONE(LoadBank__SWIG_2), ONE(LoadBank__SWIG_3), ONE(LoadBank__SWIG_5), ONE(PostEvent__SWIG_0), ONE(PostEvent__SWIG_1),
    ONE(PostEvent__SWIG_2), ONE(PostEvent__SWIG_3), ONE(PostEvent__SWIG_4), ONE(PostEvent__SWIG_5), ONE(PostEvent__SWIG_6), ONE(PostEvent__SWIG_7) };
static int same(const char *x, const char *y) { while (*x && *x == *y) { x++; y++; } return *x == *y; }

static void (*output)(long *, float *, double *);
/* the output unit in one line: initialised and started (0 = ok), how often the system asked for sound, how often it got some, the loudest sample */
API const char *lustre_sound_output(void)
{
    static char line[240]; long n[5]; float peak[2]; double rate;
    if (!output) return "";
    output(n, peak, &rate);
    snprintf(line, sizeof line, "output initialised %ld, started %ld, %.0f Hz, %ld channels, asked %ld times, answered %ld, loudest sample %.4f, left and right at most %.4f apart",
             n[0], n[1], rate, n[4], n[2], n[3], (double)peak[0], (double)peak[1]);
    return line;
}

static int exists(const char *path) { FILE *f = fopen(path, "r"); if (f) fclose(f); return f != NULL; }

__attribute__((constructor)) static void open_sound(void)
{
    Info me; char folder[900], path[1100], off[1100], begun[1100];
    if (!dladdr((const void *)open_sound, &me) || !me.file || strlen(me.file) >= sizeof folder) { snprintf(state, sizeof state, "silent: the player's folder is not known"); return; }
    snprintf(folder, sizeof folder, "%s", me.file);
    char *cut = strrchr(folder, '/'); if (!cut) return;
    *cut = 0;
    snprintf(path, sizeof path, "%s/libLustreSound.dylib", folder);
    const char *home = getenv("HOME");
    snprintf(folder, sizeof folder, "%s/Library/Application Support/Lustre", home ? home : "");
    mkdir(folder, 0755);
    snprintf(off, sizeof off, "%s/no-sound.txt", folder);
    snprintf(begun, sizeof begun, "%s/sound-starting.txt", folder);
    if (exists(begun))
    {
        rename(begun, off);
        snprintf(state, sizeof state, "silent: the last start ended while sound was starting. Delete %s to try sound again.", off);
        return;
    }
    if (exists(off)) { snprintf(state, sizeof state, "silent: switched off by %s (delete it for sound)", off); return; }
    FILE *f = fopen(begun, "w");
    if (f) { fputs("Lustre is starting its sound. This file goes away by itself.\n", f); fclose(f); snprintf(starting, sizeof starting, "%s", begun); }
    void *real = dlopen(path, 2 /* RTLD_NOW */);
    if (!real) { const char *why = dlerror(); snprintf(state, sizeof state, "silent: the sound library does not load: %s", why ? why : "no reason given"); lustre_sound_settled(); return; }
    int missing = 0; const char *first = "";
    for (int i = 0; i < lustre_count; i++) if (!dlsym(real, lustre_names[i])) { if (!missing++) first = lustre_names[i]; }
    /* (all or nothing: half an engine would be worse than none) */
    if (missing) { snprintf(state, sizeof state, "silent: %d functions are missing in the sound library, first %s", missing, first); lustre_sound_settled(); return; }
    for (int i = 0; i < lustre_count; i++) lustre_slots[i] = dlsym(real, lustre_names[i]);
    add_path = (int (*)(const char *))dlsym(real, "lustre_add_base_path");
    load_package = (int (*)(const char *, unsigned *))dlsym(real, "lustre_load_package");
    output = (void (*)(long *, float *, double *))dlsym(real, "lustre_output");
    for (int w = 0; add_path && load_package && w < (int)(sizeof watched / sizeof *watched); w++)
        for (int i = 0; i < lustre_count; i++)
            if (same(lustre_names[i], watched[w].name)) { *watched[w].real = lustre_slots[i]; lustre_slots[i] = watched[w].watch; }
    snprintf(state, sizeof state, "on (Wwise's iOS engine on the Mac, %d functions)", lustre_count);
}
