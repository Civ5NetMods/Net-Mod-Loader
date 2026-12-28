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
    const C5MLHook *hook;
    const char *owner;
    C5MLCanYieldFn canYield;
    C5MLRule rule;  // phase 0 denotes an exclusive legacy binding
} C5MLLink;
typedef struct {
    unsigned count;
    C5MLLink links[C5ML_SHARED_LIMIT];
    void (*ownerGone)(void);
    const char *conflict;
    const char *blocked[16]; // first conflicting owner in each atomic group
} C5MLBindings;
typedef void (__thiscall *C5MLVoid1)(void *,unsigned);
typedef void (__thiscall *C5MLVoid2)(void *,void *,unsigned);
typedef void (__thiscall *C5MLVoid3)(void *,void *,unsigned,unsigned);
typedef int (__thiscall *C5MLInt3)(void *,void *,const void *,unsigned);
typedef int (__thiscall *C5MLInt0)(void *);

// Sort under leases. Retain only generation-checked tickets across the game
// call. The fixed buffer is local to this invocation, including nested calls.
typedef struct {
    C5MLRecipient tickets[C5ML_EVENT_LIMIT];
    unsigned count,after;
} C5MLBatch;
static unsigned c5mlPhase(const C5MLLink *l){
    if(l->rule.phase)return l->rule.phase;
    return l->route->shape==C5ML_AFTER_INT0?C5ML_OBSERVE_AFTER:C5ML_REPLACE;
}
static unsigned c5mlRank(unsigned phase){
    return phase==C5ML_COOPERATIVE?5:phase*2;
}
static int c5mlEarlier(const C5MLLink *a,const C5MLLink *b){
    unsigned x=c5mlRank(c5mlPhase(a)),y=c5mlRank(c5mlPhase(b));
    if(x!=y)return x<y;
    if(a->rule.priority!=b->rule.priority)return a->rule.priority>b->rule.priority;
    const char *p=a->owner,*q=b->owner;
    while(*p && *p==*q){++p;++q;}
    return (unsigned char)*p<(unsigned char)*q;
}
// Earlier filters may have returned and retired. Reacquire their exact
// generation, and never query observers or a handler from a new invocation.
static int c5mlAvailable(const C5MLBatch *batch){
    for(unsigned i=0;i<batch->after;i++){
        C5MLRecipient r=batch->tickets[i];
        const C5MLLink *l=c5mlAcquireRecipient(r);
        if(!l)return 0;
        unsigned phase=c5mlPhase(l);
        int ok=!l->canYield || (phase!=C5ML_FILTER && phase!=C5ML_REPLACE) ||
               l->canYield(l->hook->handle)==1;
        c5mlReleaseRecipient(r);
        if(!ok)return 0;
    }
    return 1;
}
static int c5mlBefore(C5MLRoute *route,C5MLCall *f,C5MLBatch *batch){
    batch->count=batch->after=0;
    if(__atomic_load_n(route->entry,__ATOMIC_ACQUIRE)!=route->bridge)return 0;
    C5MLTopic *topic=&route->topic;
    unsigned serial=__atomic_load_n(&topic->serial,__ATOMIC_ACQUIRE);
    unsigned n=__atomic_load_n(&topic->extent,__ATOMIC_ACQUIRE);
    for(unsigned i=0;i<n;i++){
        C5MLRecipient r=c5mlRecipientAt(topic,i);
        if(!r.subscription || r.serial>serial)continue;
        const C5MLLink *l=c5mlAcquireRecipient(r);
        if(!l)continue;
        if(l->route!=route || l->hook->entry!=route->entry || l->hook->shape!=route->shape){
            c5mlReleaseRecipient(r);
            continue;
        }
        unsigned j=batch->count++;
        while(j && c5mlEarlier(l,batch->tickets[j-1].subscription->callbacks)){
            batch->tickets[j]=batch->tickets[j-1];
            --j;
        }
        batch->tickets[j]=r;
        if(c5mlPhase(l)!=C5ML_OBSERVE_AFTER)++batch->after;
    }
    // A module may retire before its post-call observation.
    for(unsigned i=batch->after;i<batch->count;i++)c5mlReleaseRecipient(batch->tickets[i]);
    int handled=0;
    for(unsigned i=0;i<batch->after;i++){
        C5MLRecipient r=batch->tickets[i];
        const C5MLLink *l=r.subscription->callbacks;
        if(!handled && __atomic_load_n(route->entry,__ATOMIC_ACQUIRE)==route->bridge){
            C5MLCooperative temp={*f,1};
            if(l->rule.phase==C5ML_COOPERATIVE)temp.available=c5mlAvailable(batch);
            unsigned available=temp.available;
            int consume=l->hook->handle(&temp.call);
            if(l->rule.phase!=C5ML_OBSERVE_BEFORE){
                for(unsigned j=0;j<3;j++)if(l->rule.writes&(1u<<j))f->args[j]=temp.call.args[j];
                if(available && consume==1){f->result=temp.call.result;handled=1;}
            }
        }
        c5mlReleaseRecipient(r);
    }
    return handled;
}
static void c5mlAfter(C5MLRoute *route,const C5MLCall *f,const C5MLBatch *batch,int handled){
    for(unsigned i=batch->after;i<batch->count;i++){
        C5MLRecipient r=batch->tickets[i];
        const C5MLLink *l=c5mlAcquireRecipient(r);
        if(!l)continue;
        if(l->route==route && __atomic_load_n(route->entry,__ATOMIC_ACQUIRE)==route->bridge){
            C5MLAfter post={*f,handled?C5ML_CONSUMED:C5ML_FORWARDED};
            l->hook->handle(&post.call);
        }
        c5mlReleaseRecipient(r);
    }
}
#define C5ML_ROUTES(X) \
 X(0) X(1) X(2) X(3) X(4) X(5) X(6) X(7) X(8) X(9) X(10) X(11) X(12) X(13) X(14) X(15) \
 X(16) X(17) X(18) X(19) X(20) X(21) X(22) X(23) X(24) X(25) X(26) X(27) X(28) X(29) X(30) X(31)
#define C5ML_COUNT(i) +1
static C5MLRoute routes[0 C5ML_ROUTES(C5ML_COUNT)];
#define C5ML_THUNKS(i) \
static void __thiscall forwardVoid##i(void *self,unsigned a){ \
    C5MLCall f={self,__builtin_return_address(0),{a,0,0},0}; \
    C5MLBatch bch;int handled=c5mlBefore(routes+i,&f,&bch); \
    if(!handled)((C5MLVoid1)routes[i].original)(self,f.args[0]); \
    c5mlAfter(routes+i,&f,&bch,handled); \
} \
static int __thiscall forwardInt##i(void *self,void *a,const void *b,unsigned n){ \
    C5MLCall f={self,__builtin_return_address(0),{(unsigned)a,(unsigned)b,n},0}; \
    C5MLBatch bch;int handled=c5mlBefore(routes+i,&f,&bch); \
    if(!handled)f.result=(unsigned)((C5MLInt3)routes[i].original)(self,(void*)f.args[0],(void*)f.args[1],f.args[2]); \
    c5mlAfter(routes+i,&f,&bch,handled); \
    return (int)f.result; \
} \
static void __thiscall forwardPair##i(void *self,void *object,unsigned value){ \
    C5MLCall f={self,__builtin_return_address(0),{(unsigned)object,value,0},0}; \
    C5MLBatch bch;int handled=c5mlBefore(routes+i,&f,&bch); \
    if(!handled)((C5MLVoid2)routes[i].original)(self,(void*)f.args[0],f.args[1]); \
    c5mlAfter(routes+i,&f,&bch,handled); \
} \
static void __thiscall forwardWords##i(void *self,void *object,unsigned a,unsigned b){ \
    C5MLCall f={self,__builtin_return_address(0),{(unsigned)object,a,b},0}; \
    C5MLBatch bch;int handled=c5mlBefore(routes+i,&f,&bch); \
    if(!handled)((C5MLVoid3)routes[i].original)(self,(void*)f.args[0],f.args[1],f.args[2]); \
    c5mlAfter(routes+i,&f,&bch,handled); \
} \
static int __thiscall afterInt##i(void *self){ \
    C5MLCall f={self,__builtin_return_address(0),{0,0,0},0}; \
    C5MLBatch bch;c5mlBefore(routes+i,&f,&bch); \
    f.result=(unsigned)((C5MLInt0)routes[i].original)(self); \
    c5mlAfter(routes+i,&f,&bch,0); \
    return (int)f.result; \
}
C5ML_ROUTES(C5ML_THUNKS)
#define C5ML_ROW(i) {forwardVoid##i,forwardInt##i,afterInt##i,forwardPair##i,forwardWords##i},
static void *const bridges[][5]={C5ML_ROUTES(C5ML_ROW)};
#undef C5ML_ROW
#undef C5ML_THUNKS
#undef C5ML_COUNT
#undef C5ML_ROUTES

static const void *c5mlConnectHook(const void *p){return p;}
static inline unsigned c5mlOriginal(unsigned entry,unsigned observed){
    for(unsigned i=0;i<sizeof routes/sizeof *routes;i++){
        C5MLRoute *r=routes+i;
        if(!r->entry)break;
        if((unsigned)r->entry==entry && (unsigned)r->bridge==observed &&
           __atomic_load_n(r->entry,__ATOMIC_ACQUIRE)==r->bridge)
            return (unsigned)r->original;
    }
    return observed;
}
static int c5mlRuleOK(const C5MLHook *h,const C5MLRule *p){
    if(!h->entry || !h->original || !h->handle || h->shape<1 || h->shape>5)return 0;
    if(!p)return 1;
    if(p->phase<C5ML_OBSERVE_BEFORE || p->phase>C5ML_COOPERATIVE || p->group>=16)return 0;
    if(h->shape==C5ML_AFTER_INT0 && p->phase!=C5ML_OBSERVE_AFTER)return 0;
    if(p->phase==C5ML_OBSERVE_BEFORE || p->phase==C5ML_OBSERVE_AFTER || p->phase==C5ML_COOPERATIVE)return !p->writes;
    unsigned allowed=h->shape==C5ML_VOID_WORD?1:h->shape==C5ML_VOID_PTR_WORD?3:7;
    return !(p->writes&~allowed);
}
// The owner thread alone mutates routes and reads binding metadata here.
static C5MLRoute *c5mlRouteFor(const C5MLHook *h,const C5MLRule *rule,C5MLBindings *b){
    for(unsigned i=0;i<sizeof routes/sizeof *routes;i++){
        C5MLRoute *r=routes+i;
        if(!r->entry){
            if(!c5mlValidTarget(h))return 0;
            r->entry=h->entry;r->shape=h->shape;r->original=h->original;
            r->bridge=bridges[i][h->shape-1];
            return r;
        }
        if(r->entry!=h->entry)continue;
        // A conflicting claim must refer to the same verified game method.
        // An invalid descriptor or a replaced slot cannot be fixed by unloading.
        if(r->shape!=h->shape || r->original!=h->original)return 0;
        if(!r->topic.extent){
            return c5mlValidTarget(h)?r:0;
        }
#ifdef C5ML_VALID_BRIDGE
        if(!C5ML_VALID_BRIDGE(h,r->bridge))return 0;
#else
        return 0;
#endif
        for(unsigned j=0;j<r->topic.extent;j++){
            C5MLSubscription *s=r->topic.items[j];
            if(!s)continue;
            const C5MLLink *l=s->callbacks;
            if(!rule || !l->rule.phase ||
               (rule->writes&l->rule.writes) ||
               (rule->phase==C5ML_REPLACE && l->rule.phase==C5ML_REPLACE)){
                b->conflict=l->owner;
                b->blocked[rule?rule->group:0]=l->owner;
                return 0;
            }
        }
        return r;
    }
    return 0;
}
// Unsubscribe only while closed and drained. Never overwrite another owner.
static int c5mlRollback(C5MLBindings *b,unsigned keep){
    while(b->count>keep){
        C5MLLink *link=b->links+b->count-1;
        C5MLRoute *r=link->route;
        if(!c5mlUnsubscribe(&r->topic,&link->subscription))return 0;
        if(!r->topic.extent && __atomic_load_n(r->entry,__ATOMIC_ACQUIRE)==r->bridge)
            c5mlExchange(r->entry,r->bridge,r->original);
        link->route=0;link->hook=0;link->owner=0;link->canYield=0;
        --b->count;
    }
    return 1;
}
static int c5mlDetach(C5MLBindings *b){
    if(!c5mlRollback(b,0))return 0;
    b->ownerGone=0;
    return 1;
}
static int c5mlAdd(C5MLBindings *b,C5MLLifetime *life,const C5MLHook *h,
                   const C5MLRule *rule,const char *owner){
    C5MLRoute *r=c5mlRouteFor(h,rule,b);
    C5MLLink *link=b->links+b->count;
    if(!r || (link->subscription.lifetime && link->subscription.lifetime!=life))return 0;
    unsigned shared=r->topic.extent;
    if(!link->subscription.lifetime)link->subscription.lifetime=life;
    link->hook=h;link->route=r;link->owner=owner;
    link->rule=rule?*rule:(C5MLRule){0,0,7,0};
    if(!c5mlSubscribe(&r->topic,&link->subscription,c5mlConnectHook,link))return 0;
    ++b->count;
    return shared || c5mlExchange(r->entry,r->original,r->bridge);
}
static int c5mlAttachLegacy(C5MLBindings *b,C5MLLifetime *life,const C5MLHooks *set,const char *owner){
    b->conflict=0;
    for(unsigned i=0;i<16;i++)b->blocked[i]=0;
    if(b->count || !set || set->size!=sizeof *set || set->abi!=C5ML_HOOK_ABI ||
       !set->items || !set->count || set->count>C5ML_MAX_HOOKS)return 0;
    for(unsigned i=0;i<set->count;i++)
        for(unsigned j=0;j<i;j++)if(set->items[i].entry==set->items[j].entry)return 0;
    for(unsigned i=0;i<set->count;i++){
        const C5MLHook *h=set->items+i;
        if(!c5mlRuleOK(h,0) || !c5mlAdd(b,life,h,0,owner)){
            c5mlDetach(b);
            return 0;
        }
    }
    b->ownerGone=set->ownerGone;
    return 1;
}
static inline int c5mlAttach(C5MLBindings *b,C5MLLifetime *life,const C5MLHooks *set){
    return c5mlAttachLegacy(b,life,set,"legacy");
}
static inline int c5mlAttachV2(C5MLBindings *b,C5MLLifetime *life,const C5MLHooksV2 *set,const char *owner){
    b->conflict=0;
    for(unsigned i=0;i<16;i++)b->blocked[i]=0;
    if(b->count || !set || set->size!=sizeof *set || set->abi!=C5ML_SHARED_ABI ||
       !set->items || !set->rules || !owner || !*owner || !set->count || set->count>C5ML_SHARED_LIMIT)return 0;
    unsigned requested=0,active=0;
    for(unsigned i=0;i<set->count;i++){
        const C5MLRule *p=set->rules+i;
        if(!c5mlRuleOK(set->items+i,p) || (p->group && !set->bound))return 0;
        for(unsigned j=0;j<i;j++)if(set->items[i].entry==set->items[j].entry)return 0;
        requested|=1u<<p->group;
    }
    for(unsigned group=0;group<16;group++)if(requested&(1u<<group)){
        unsigned mark=b->count;
        for(unsigned i=0;i<set->count;i++){
            const C5MLRule *p=set->rules+i;
            if(p->group!=group)continue;
            if(!c5mlAdd(b,life,set->items+i,p,owner)){
                if(!group || !c5mlRollback(b,mark)){c5mlDetach(b);return 0;}
                break;
            }
        }
        if(b->count>mark)active|=1u<<group;
    }
    if(!active)return 0;
    b->ownerGone=set->ownerGone;
    if(set->bound)set->bound(active);
    return 1;
}
