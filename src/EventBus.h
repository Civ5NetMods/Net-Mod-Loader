#pragma once
#include "ModuleLifetime.h"

// One topic per event kind. Storage for subscriptions and lifetimes belongs
// to the loader, not to the DLL. These addresses are stable for the whole
// process. A module generation may subscribe once per topic. The UI owner
// binds before publishing its lifetime and unbinds after the last reader.
enum { C5ML_EVENT_LIMIT=128 }; // same maximum as the catalogue
typedef struct {
    C5MLLifetime *lifetime;
    const void *callbacks;
    unsigned serial;
} C5MLSubscription;
typedef struct {
    int (*activate)(void);
    void (*idle)(void);
    unsigned extent,serial;
    C5MLSubscription *items[C5ML_EVENT_LIMIT];
} C5MLTopic;
typedef struct {
    C5MLSubscription *subscription;
    unsigned instance,serial;
} C5MLRecipient;
typedef const void *(*C5MLConnect)(const void *context);

static inline int c5mlSubscribe(C5MLTopic *topic,C5MLSubscription *sub,
                                C5MLConnect connect,const void *context){
    if(!sub || !sub->lifetime || sub->callbacks || !connect ||
       __atomic_load_n(&sub->lifetime->state,__ATOMIC_ACQUIRE)!=C5ML_CLOSED)return 0;
    unsigned n=__atomic_load_n(&topic->extent,__ATOMIC_ACQUIRE);
    unsigned index=n;
    for(unsigned i=0;i<n;i++){
        C5MLSubscription *other=topic->items[i];
        if(!other){if(index==n)index=i;continue;}
        if(other->lifetime==sub->lifetime)return 0;
    }
    unsigned serial=__atomic_load_n(&topic->serial,__ATOMIC_RELAXED);
    if(index>=C5ML_EVENT_LIMIT || serial==0xffffffffu)return 0;
    if(!n && topic->activate && !topic->activate())return 0;
    const void *callbacks=connect(context);
    if(!callbacks){
        if(!n && topic->idle)topic->idle();
        return 0;
    }
    sub->callbacks=callbacks;
    __atomic_store_n(&sub->serial,serial+1,__ATOMIC_RELEASE);
    __atomic_store_n(&topic->items[index],sub,__ATOMIC_RELEASE);
    if(index==n)__atomic_store_n(&topic->extent,n+1,__ATOMIC_RELEASE);
    __atomic_store_n(&topic->serial,serial+1,__ATOMIC_RELEASE);
    return 1;
}
static inline int c5mlUnsubscribe(C5MLTopic *topic,C5MLSubscription *sub){
    if(!sub || !sub->lifetime ||
       __atomic_load_n(&sub->lifetime->state,__ATOMIC_ACQUIRE)!=C5ML_CLOSED)return 0;
    if(!sub->callbacks)return 1;
    unsigned n=__atomic_load_n(&topic->extent,__ATOMIC_ACQUIRE);
    for(unsigned i=0;i<n;i++){
        if(topic->items[i]!=sub)continue;
        // Never move a live subscriber while a worker is taking a snapshot.
        // Holes are reclaimed at the next subscription.
        __atomic_store_n(&topic->items[i],(C5MLSubscription *)0,__ATOMIC_RELEASE);
        sub->callbacks=0;
        while(n && !topic->items[n-1])--n;
        __atomic_store_n(&topic->extent,n,__ATOMIC_RELEASE);
        if(!n && topic->idle)topic->idle();
        return 1;
    }
    return 0;
}
static inline const void *c5mlAcquireRecipient(C5MLRecipient r){
    if(!r.subscription || !r.instance || !c5mlEnter(r.subscription->lifetime,r.instance))return 0;
    if(__atomic_load_n(&r.subscription->serial,__ATOMIC_ACQUIRE)==r.serial &&
       r.subscription->callbacks)return r.subscription->callbacks;
    c5mlLeave(r.subscription->lifetime);
    return 0;
}
static inline void c5mlReleaseRecipient(C5MLRecipient r){
    c5mlLeave(r.subscription->lifetime);
}
static inline C5MLRecipient c5mlRecipientAt(C5MLTopic *topic,unsigned index){
    C5MLSubscription *s=__atomic_load_n(&topic->items[index],__ATOMIC_ACQUIRE);
    C5MLRecipient r={s,s?__atomic_load_n(&s->lifetime->generation,__ATOMIC_ACQUIRE):0,
                     s?__atomic_load_n(&s->serial,__ATOMIC_ACQUIRE):0};
    return r;
}
