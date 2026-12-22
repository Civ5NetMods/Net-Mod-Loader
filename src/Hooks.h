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
