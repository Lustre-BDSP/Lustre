/* Lustre: a sound engine that plays nothing.
 *
 * A stand-in for the library Wwise's Unity integration calls (AkSoundEngine), for test players on a system the supplied Wwise has no
 * library for (Apple silicon). The game runs without sound but does not notice: banks "load", events "play" for a moment and end, so
 * no script or battle waits for a sound forever. Lustre's own code; nothing of Audiokinetic's is in it. The functions with an answer
 * worth giving are here; build.py adds the rest of the names the integration declares as functions that do nothing.
 *
 * Overloads are named by their parameters here (CSharp_LoadBank__sppo: string, pointer, pointer, out); build.py gives them the
 * integration's own numbers, which differ between systems.
 *
 * No C library, no threads: Unity calls all of this from its main thread.
 */
typedef unsigned int u32;
typedef unsigned long long u64;
#ifdef NARROW_STRINGS                                       /* (build.py: how this system's integration hands strings over) */
typedef unsigned char wide;
#else
typedef unsigned short wide;
#endif
#define API __attribute__((visibility("default")))

enum { OK = 1, END_OF_EVENT = 1, DURATION = 8, BANK = 0x40000000 };
enum { PLAYING = 512, CALLS = 1024, FRAMES = 30 };           /* an event lasts FRAMES frames (LateUpdate asks once a frame) */

typedef struct { u32 id, event, due; u64 object; void *package; } Event;
typedef struct Call { struct Call *next; void *package; u32 type, id, event; u64 object; } Call;

static Event events[PLAYING];                               /* id 0: free */
static Call queue[CALLS], given[CALLS];
static u32 queued, frame, last_id, started;
char lustre_silent_block[65536];                            /* what every "new" object points at (build.py) */

API u32 CSharp_IsInitialized(void) { return started; }
API int CSharp_Init(void *settings) { started = 1; return OK; }
API void CSharp_Term(void) { started = 0; }
API u32 CSharp_GetBufferTick(void) { return ++frame; }      /* (it moves: the engine is not taken for a stopped one) */
API u32 CSharp_GetMajorMinorVersion(void) { return 2019u << 16 | 2u; }

/* Wwise's documented name hash: 32-bit FNV-1 of the lower-case name */
static u32 hash(const wide *name)
{
    u32 h = 2166136261u;
    for (; name && *name; name++)
    {
        wide c = *name >= 'A' && *name <= 'Z' ? *name + 32 : *name;
        h = h * 16777619u ^ (unsigned char)c;
    }
    return h;
}
API u32 CSharp_GetIDFromString__s(const wide *name) { return hash(name); }

static void call(void *package, u32 type, u32 id, u32 event, u64 object)
{
    if (!package || queued == CALLS) return;
    Call *c = &queue[queued++];
    c->next = 0; c->package = package; c->type = type; c->id = id; c->event = event; c->object = object;
}

/* ---- banks: loaded at once, reported with the next frame's callbacks */
static u32 bank_of(const wide *name)                        /* (the ID of the name without .bnk) */
{
    wide stem[256];
    int n = 0;
    for (; name && name[n] && n < 255; n++) stem[n] = name[n];
    if (n > 4 && stem[n - 4] == '.') n -= 4;
    stem[n] = 0;
    return hash(stem);
}
API int CSharp_LoadBank__so(const wide *name, u32 *id) { if (id) *id = bank_of(name); return OK; }
API int CSharp_LoadBank__sppo(const wide *name, void *function, void *cookie, u32 *id)
{
    u32 bank = bank_of(name);
    if (id) *id = bank;
    call(cookie, BANK, bank, 0, 0);
    return OK;
}
API int CSharp_LoadBank__upp(u32 bank, void *function, void *cookie) { call(cookie, BANK, bank, 0, 0); return OK; }
API int CSharp_UnloadBank__sppp(const wide *name, void *memory, void *function, void *cookie) { call(cookie, BANK, bank_of(name), 0, 0); return OK; }
API int CSharp_UnloadBank__uppp(u32 bank, void *memory, void *function, void *cookie) { call(cookie, BANK, bank, 0, 0); return OK; }
API int CSharp_PrepareBank__isppi(int how, const wide *name, void *function, void *cookie, int content) { call(cookie, BANK, bank_of(name), 0, 0); return OK; }
API int CSharp_PrepareBank__ispp(int how, const wide *name, void *function, void *cookie) { call(cookie, BANK, bank_of(name), 0, 0); return OK; }
API int CSharp_PrepareBank__iuppi(int how, u32 bank, void *function, void *cookie, int content) { call(cookie, BANK, bank, 0, 0); return OK; }
API int CSharp_PrepareBank__iupp(int how, u32 bank, void *function, void *cookie) { call(cookie, BANK, bank, 0, 0); return OK; }
API int CSharp_LoadAndDecodeBank(const wide *name, int keep, u32 *id) { if (id) *id = bank_of(name); return OK; }

/* ---- events */
static u32 post(u32 event, u64 object, u32 flags, void *package)
{
    int slot = 0;
    for (int i = 0; i < PLAYING; i++)
    {
        if (!events[i].id) { slot = i; break; }
        if ((int)(events[i].due - events[slot].due) < 0) slot = i;
    }
    Event *e = &events[slot];
    if (e->id) call(e->package, END_OF_EVENT, e->id, e->event, e->object);      /* (all in use: the oldest ends now) */
    if (!++last_id) ++last_id;
    e->id = last_id; e->event = event; e->object = object; e->package = package; e->due = frame + FRAMES;
    if (flags & DURATION) call(package, DURATION, e->id, event, object);
    return e->id;
}
API u32 CSharp_PostEvent__uUuppupu(u32 e, u64 o, u32 f, void *fn, void *p, u32 n, void *x, u32 id) { return post(e, o, f, p); }
API u32 CSharp_PostEvent__uUuppup(u32 e, u64 o, u32 f, void *fn, void *p, u32 n, void *x) { return post(e, o, f, p); }
API u32 CSharp_PostEvent__uUupp(u32 e, u64 o, u32 f, void *fn, void *p) { return post(e, o, f, p); }
API u32 CSharp_PostEvent__uU(u32 e, u64 o) { return post(e, o, 0, 0); }
API u32 CSharp_PostEvent__sUuppupu(const wide *e, u64 o, u32 f, void *fn, void *p, u32 n, void *x, u32 id) { return post(hash(e), o, f, p); }
API u32 CSharp_PostEvent__sUuppup(const wide *e, u64 o, u32 f, void *fn, void *p, u32 n, void *x) { return post(hash(e), o, f, p); }
API u32 CSharp_PostEvent__sUupp(const wide *e, u64 o, u32 f, void *fn, void *p) { return post(hash(e), o, f, p); }
API u32 CSharp_PostEvent__sU(const wide *e, u64 o) { return post(hash(e), o, 0, 0); }

static Event *find(u32 id)
{
    for (int i = 0; id && i < PLAYING; i++) if (events[i].id == id) return &events[i];
    return 0;
}
API u32 CSharp_GetEventIDFromPlayingID(u32 id) { Event *e = find(id); return e ? e->event : 0; }
API int CSharp_GetPlayingIDsFromGameObject(u64 object, u32 *count, u32 *ids)
{
    u32 n = 0, room = count ? *count : 0;
    for (int i = 0; i < PLAYING; i++)
        if (events[i].id && events[i].object == object) { if (ids && n < room) ids[n] = events[i].id; n++; }
    if (count) *count = ids && n > room ? room : n;
    return OK;
}
static void stop(Event *e) { if (e) e->due = frame; }
API void CSharp_StopPlayingID__uii(u32 id, int ms, int curve) { stop(find(id)); }
API void CSharp_StopPlayingID__ui(u32 id, int ms) { stop(find(id)); }
API void CSharp_StopPlayingID__u(u32 id) { stop(find(id)); }
API void CSharp_StopAll__U(u64 object) { for (int i = 0; i < PLAYING; i++) if (events[i].id && events[i].object == object) stop(&events[i]); }
API void CSharp_StopAll__(void) { for (int i = 0; i < PLAYING; i++) if (events[i].id) stop(&events[i]); }
static void forget(u32 id, void *package, u64 object)       /* (one of the three is given) */
{
    for (int i = 0; i < PLAYING; i++)
        if (events[i].id && ((id && events[i].id == id) || (package && events[i].package == package) || (object && events[i].object == object))) events[i].package = 0;
    for (u32 i = 0; i < queued; i++)
        if (queue[i].type != BANK && ((id && queue[i].id == id) || (package && queue[i].package == package) || (object && queue[i].object == object))) queue[i].package = 0;
}
API void CSharp_CancelEventCallback(u32 id) { forget(id, 0, 0); }
API void CSharp_CancelEventCallbackCookie(void *package) { forget(0, package, 0); }
API void CSharp_CancelEventCallbackGameObject(u64 object) { forget(0, 0, object); }
API int CSharp_GetSourcePlayPosition__uob(u32 id, int *ms, int extrapolate) { if (ms) *ms = 0; return OK; }
API int CSharp_GetSourcePlayPosition__uo(u32 id, int *ms) { if (ms) *ms = 0; return OK; }
API int CSharp_GetRTPCValue__uUuoo(u32 id, u64 object, u32 playing, float *value, int *type) { if (value) *value = 0; return OK; }
API int CSharp_GetRTPCValue__sUuoo(const wide *name, u64 object, u32 playing, float *value, int *type) { if (value) *value = 0; return OK; }
API int CSharp_GetState__uo(u32 group, u32 *state) { if (state) *state = 0; return OK; }
API int CSharp_GetState__so(const wide *group, u32 *state) { if (state) *state = 0; return OK; }
API const wide *CSharp_GetCurrentLanguage(void) { static const wide none[1]; return none; }

/* ---- the callback queue: the integration walks it once a frame, between Lock and Unlock. What a callback posts meanwhile goes to
 * the queue of the next frame (`given` is a copy). */
API int CSharp_AkCallbackSerializer_Init(void *memory, u32 bytes) { return OK; }
API void CSharp_AkCallbackSerializer_Term(void) { queued = 0; }
API void *CSharp_AkCallbackSerializer_Lock(void)
{
    frame++;
    for (int i = 0; i < PLAYING; i++)
        if (events[i].id && (int)(frame - events[i].due) >= 0)
        {
            Event e = events[i];
            events[i].id = 0;
            call(e.package, END_OF_EVENT, e.id, e.event, e.object);
        }
    u32 n = 0;
    for (u32 i = 0; i < queued; i++)
        if (queue[i].package)
        {
            given[n].package = queue[i].package; given[n].type = queue[i].type; given[n].id = queue[i].id;
            given[n].event = queue[i].event; given[n].object = queue[i].object; given[n].next = 0;
            if (n) given[n - 1].next = &given[n];
            n++;
        }
    queued = 0;
    return n ? given : 0;
}
API void CSharp_AkCallbackSerializer_Unlock(void) { }
API void *CSharp_AkSerializedCallbackHeader_pPackage_get(Call *c) { return c->package; }
API void *CSharp_AkSerializedCallbackHeader_pNext_get(Call *c) { return c->next; }
API int CSharp_AkSerializedCallbackHeader_eType_get(Call *c) { return (int)c->type; }
API void *CSharp_AkSerializedCallbackHeader_GetData(Call *c) { return c; }
API u64 CSharp_AkCallbackInfo_gameObjID_get(Call *c) { return c ? c->object : 0; }
API u32 CSharp_AkEventCallbackInfo_playingID_get(Call *c) { return c ? c->id : 0; }
API u32 CSharp_AkEventCallbackInfo_eventID_get(Call *c) { return c ? c->event : 0; }
API void *CSharp_AkEventCallbackInfo_SWIGUpcast(void *c) { return c; }
API void *CSharp_AkDurationCallbackInfo_SWIGUpcast(void *c) { return c; }
API float CSharp_AkDurationCallbackInfo_fDuration_get(Call *c) { return FRAMES * 1000.f / 60; }
API float CSharp_AkDurationCallbackInfo_fEstimatedDuration_get(Call *c) { return FRAMES * 1000.f / 60; }
API u32 CSharp_AkBankCallbackInfo_bankID_get(Call *c) { return c ? c->id : 0; }
API int CSharp_AkBankCallbackInfo_loadResult_get(Call *c) { return OK; }
