#pragma once
// Native API for signed, managed Windows x86 modules. Never exposed to Lua.
// Service and descriptors are borrowed. Keep descriptors immutable while bound.
enum { C5ML_HOOK_ABI=1, C5ML_VOID_WORD=1, C5ML_INT_PTR_PTR_WORD=2, C5ML_AFTER_INT0=3,
       C5ML_VOID_PTR_WORD=4, C5ML_VOID_PTR_WORD_WORD=5, C5ML_MAX_HOOKS=8 };
typedef struct {
    void *self,*caller;
    unsigned args[3],result;
} C5MLCall;
// Return 0 to forward (possibly edited arguments), 1 to consume.
// VOID_PTR_WORD wraps void __thiscall(void *self, void *object, unsigned value).
// VOID_PTR_WORD_WORD has a second unsigned argument after value.
// AFTER_INT0 observes int __thiscall(void *self) after it returns. The
// original runs outside the lease. Its return value cannot be changed.
// No Lua access, no deferred pointers and no exceptions on this path.
typedef int (*C5MLHandler)(C5MLCall *);
typedef struct {
    unsigned shape;
    void **entry,*original;
    C5MLHandler handle;
} C5MLHook;
typedef struct {
    unsigned size,abi,count;
    const C5MLHook *items;
    void (*ownerGone)(void);
} C5MLHooks;
typedef struct {
    unsigned size,abi;
    void *image;
    // Legacy ABI for released modules (Net System Fixes 0.2.0). New code uses
    // local contracts in Civ5Image.h. Legacy calls are synchronous on the owner thread.
    int (*matchesExe)(const unsigned char digest[32]);
} C5MLHookService;
typedef const C5MLHooks *(*C5MLBindHooksFn)(const C5MLHookService *);

// Optional C5MLBindHooksV2 export. Keep the v1 structures above byte-for-byte
// compatible. Export both for a mutually exclusive fallback on older loaders.
enum { C5ML_SHARED_ABI=2, C5ML_SHARED_LIMIT=16 };
enum { C5ML_OBSERVE_BEFORE=1, C5ML_FILTER, C5ML_REPLACE, C5ML_OBSERVE_AFTER };
// Runs after ordinary filters and before a replacement. No argument writes.
// When available is zero, abandon the attempt and let dispatch continue.
enum { C5ML_COOPERATIVE=5 };
typedef struct { C5MLCall call; unsigned available; } C5MLCooperative;
// Optional V2 export C5MLCanYield. A pure query, no retained pointers.
typedef int (*C5MLCanYieldFn)(C5MLHandler ownHandler);
// Optional C5MLGroupName export. Static UTF-8 caption, or NULL for no label.
typedef const char *(*C5MLGroupNameFn)(unsigned group,int russian);
enum { C5ML_FORWARDED=1, C5ML_CONSUMED };
// Only OBSERVE_AFTER receives this extended copy. Do not follow pointers
// after the call. CONSUMED includes a replacement that ran the original itself.
typedef struct { C5MLCall call; unsigned outcome; } C5MLAfter;
typedef struct {
    unsigned phase;
    int priority;     // Larger first, then ascending signed module ID.
    unsigned writes;  // Exclusive args[] bit mask, zero for observers.
    unsigned group;   // 0 required. 1..15 independently optional, atomic groups.
} C5MLRule;
typedef struct {
    unsigned size,abi,count;
    const C5MLHook *items;
    void (*ownerGone)(void);
    const C5MLRule *rules; // one per item
    void (*bound)(unsigned groups); // before Lua init, required for optional groups
} C5MLHooksV2;
typedef struct {
    unsigned size,abi;
    void *image;
    // Binding thread only. Translate an installed loader bridge back to
    // its original ONLY for the matching slot. Unknown values stay unchanged.
    unsigned (*original)(unsigned entry,unsigned observed);
} C5MLHookServiceV2;
typedef const C5MLHooksV2 *(*C5MLBindHooksV2Fn)(const C5MLHookServiceV2 *);
