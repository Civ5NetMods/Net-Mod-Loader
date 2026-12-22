#pragma once
#include "Hooks.h"
#include "EventBus.h"

// Each compiled entry point is permanently paired with one EXE slot and
// original function. A thread can cache its address before we even enter.
// Only the subscription is detachable. Owners serialize install and removal.
typedef struct {
    void **entry,*original,*bridge;
    unsigned shape;
    C5MLTopic topic;
} C5MLRoute;
typedef struct {
    C5MLRoute *route;
    C5MLSubscription subscription;
} C5MLLink;
typedef struct {
    unsigned count;
    C5MLLink links[C5ML_MAX_HOOKS];
    void (*ownerGone)(void);
} C5MLBindings;
typedef void (__thiscall *C5MLVoid1)(void *,unsigned);
typedef void (__thiscall *C5MLVoid2)(void *,void *,unsigned);
typedef void (__thiscall *C5MLVoid3)(void *,void *,unsigned,unsigned);
typedef int (__thiscall *C5MLInt3)(void *,void *,const void *,unsigned);
typedef int (__thiscall *C5MLInt0)(void *);
static int c5mlInvoke(C5MLRoute *route,C5MLCall *f){
    C5MLRecipient r=c5mlRecipientAt(&route->topic,0);
    const C5MLHook *h=c5mlAcquireRecipient(r);
    if(!h)return 0;
    int handled=0;
    if(h->entry==route->entry && h->shape==route->shape && __atomic_load_n(route->entry,__ATOMIC_ACQUIRE)==route->bridge)
        handled=h->handle(f);
    c5mlReleaseRecipient(r);
    return handled==1;
}
#define C5ML_ROUTES(X) \
 X(0) X(1) X(2) X(3) X(4) X(5) X(6) X(7) X(8) X(9) X(10) X(11) X(12) X(13) X(14) X(15) \
 X(16) X(17) X(18) X(19) X(20) X(21) X(22) X(23) X(24) X(25) X(26) X(27) X(28) X(29) X(30) X(31)
#define C5ML_COUNT(i) +1
static C5MLRoute routes[0 C5ML_ROUTES(C5ML_COUNT)];
#define C5ML_THUNKS(i) \
static void __thiscall forwardVoid##i(void *self,unsigned a){ \
    C5MLCall f={self,__builtin_return_address(0),{a,0,0},0}; \
    if(!c5mlInvoke(routes+i,&f))((C5MLVoid1)routes[i].original)(self,f.args[0]); \
} \
static int __thiscall forwardInt##i(void *self,void *a,const void *b,unsigned n){ \
    C5MLCall f={self,__builtin_return_address(0),{(unsigned)a,(unsigned)b,n},0}; \
    if(c5mlInvoke(routes+i,&f))return (int)f.result; \
    return ((C5MLInt3)routes[i].original)(self,(void*)f.args[0],(void*)f.args[1],f.args[2]); \
} \
static void __thiscall forwardPair##i(void *self,void *object,unsigned value){ \
    C5MLCall f={self,__builtin_return_address(0),{(unsigned)object,value,0},0}; \
    if(!c5mlInvoke(routes+i,&f))((C5MLVoid2)routes[i].original)(self,(void*)f.args[0],f.args[1]); \
} \
static void __thiscall forwardWords##i(void *self,void *object,unsigned a,unsigned b){ \
    C5MLCall f={self,__builtin_return_address(0),{(unsigned)object,a,b},0}; \
    if(!c5mlInvoke(routes+i,&f))((C5MLVoid3)routes[i].original)(self,(void*)f.args[0],f.args[1],f.args[2]); \
} \
static int __thiscall afterInt##i(void *self){ \
    int result=((C5MLInt0)routes[i].original)(self); \
    C5MLCall f={self,__builtin_return_address(0),{0,0,0},(unsigned)result}; \
    c5mlInvoke(routes+i,&f); \
    return result; \
}
C5ML_ROUTES(C5ML_THUNKS)
#define C5ML_ROW(i) {forwardVoid##i,forwardInt##i,afterInt##i,forwardPair##i,forwardWords##i},
static void *const bridges[][5]={C5ML_ROUTES(C5ML_ROW)};
#undef C5ML_ROW
#undef C5ML_THUNKS
#undef C5ML_COUNT
#undef C5ML_ROUTES

static const void *c5mlConnectHook(const void *p){return p;}
static C5MLRoute *c5mlRouteFor(const C5MLHook *h){
    if(!h->entry || !h->original || !h->handle ||
       (h->shape!=C5ML_VOID_WORD && h->shape!=C5ML_INT_PTR_PTR_WORD &&
        h->shape!=C5ML_AFTER_INT0 && h->shape!=C5ML_VOID_PTR_WORD &&
        h->shape!=C5ML_VOID_PTR_WORD_WORD))return 0;
    for(unsigned i=0;i<sizeof routes/sizeof *routes;i++){
        C5MLRoute *r=routes+i;
        if(!r->entry){
            if(!c5mlValidTarget(h))return 0;
            r->entry=h->entry;r->shape=h->shape;r->original=h->original;
            r->bridge=bridges[i][h->shape-1];
            return r;
        }
        if(r->entry==h->entry){
            if(r->shape!=h->shape || r->original!=h->original || r->topic.extent)return 0;
            return c5mlValidTarget(h)?r:0;
        }
    }
    return 0;
}
// Unsubscribe only while closed and drained. Never overwrite another owner.
// On an OS restore failure the resident bridge still forwards safely.
static int c5mlDetach(C5MLBindings *b){
    while(b->count){
        C5MLLink *link=b->links+b->count-1;
        C5MLRoute *r=link->route;
        if(!c5mlUnsubscribe(&r->topic,&link->subscription))return 0;
        if(__atomic_load_n(r->entry,__ATOMIC_ACQUIRE)==r->bridge)
            c5mlExchange(r->entry,r->bridge,r->original);
        link->route=0;
        --b->count;
    }
    b->ownerGone=0;
    return 1;
}
static int c5mlAttach(C5MLBindings *b,C5MLLifetime *life,const C5MLHooks *set){
    if(b->count || !set || set->size!=sizeof *set || set->abi!=C5ML_HOOK_ABI ||
       !set->items || !set->count || set->count>C5ML_MAX_HOOKS)return 0;
    for(unsigned i=0;i<set->count;i++){
        const C5MLHook *h=set->items+i;
        C5MLRoute *r=c5mlRouteFor(h);
        C5MLLink *link=b->links+i;
        if(!r || (link->subscription.lifetime && link->subscription.lifetime!=life))goto fail;
        if(!link->subscription.lifetime)link->subscription.lifetime=life;
        if(!c5mlSubscribe(&r->topic,&link->subscription,c5mlConnectHook,h))goto fail;
        link->route=r;
        ++b->count;
        if(!c5mlExchange(r->entry,r->original,r->bridge))goto fail;
    }
    b->ownerGone=set->ownerGone;
    return 1;
fail:
    c5mlDetach(b);
    return 0;
}
