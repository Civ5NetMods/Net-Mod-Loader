#pragma once
#include "Admission.h"
#include "EventBus.h"

static inline unsigned c5mlNextRoom(unsigned *serial){
    if(*serial==0xffffffffu)return 0;
    return ++*serial;
}
typedef struct {
    C5MLTopic topic;
    const C5MLAdmissionService *service;
    unsigned epoch;
} C5MLAdmissionBus;
typedef struct {
    const C5MLAdmissionService *service;
    C5MLBindAdmissionFn bind;
} C5MLAdmissionBinding;

static inline const void *c5mlConnectAdmission(const void *context){
    const C5MLAdmissionBinding *b=context;
    if(b->service->status(0,0,0)!=C5ML_NETWORK_READY)return 0;
    const C5MLAdmissionClient *c=b->bind(b->service);
    if(!c || c->size!=sizeof *c || c->abi!=C5ML_ADMISSION_ABI ||
       !c->room || !c->decide || !c->endRoom)return 0;
    return c;
}
static inline int c5mlAttachAdmission(C5MLAdmissionBus *bus,C5MLSubscription *sub,C5MLBindAdmissionFn bind){
    const C5MLAdmissionService *service=bus->service;
    if(!bind || !service || !service->status || !service->nextRoom ||
       service->size!=sizeof *service || service->abi!=C5ML_ADMISSION_ABI)return 0;
    C5MLAdmissionBinding binding={service,bind};
    return c5mlSubscribe(&bus->topic,sub,c5mlConnectAdmission,&binding);
}
static inline void c5mlEndSubscription(C5MLSubscription *s){
    C5MLRecipient r={s,__atomic_load_n(&s->lifetime->generation,__ATOMIC_ACQUIRE),
                     __atomic_load_n(&s->serial,__ATOMIC_ACQUIRE)};
    const C5MLAdmissionClient *client=c5mlAcquireRecipient(r);
    if(client){
        client->endRoom();
        c5mlReleaseRecipient(r);
    }
}
static inline void c5mlEndAdmissionRoom(C5MLAdmissionBus *bus){
    // Odd while the owner is ending the subscribers' rooms.
    __atomic_fetch_add(&bus->epoch,1,__ATOMIC_ACQ_REL);
    unsigned n=__atomic_load_n(&bus->topic.extent,__ATOMIC_ACQUIRE);
    for(unsigned i=0;i<n;i++){
        C5MLSubscription *s=bus->topic.items[i];
        if(s)c5mlEndSubscription(s);
    }
    __atomic_fetch_add(&bus->epoch,1,__ATOMIC_RELEASE);
}
// No DLL pointers survive the lease. A delayed request retains only loader
// slots, instance numbers and room IDs. A new subscriber cannot receive it.
typedef struct {
    C5MLRecipient recipient;
    unsigned room;
} C5MLAdmissionTicket;
typedef struct {
    unsigned epoch,count;
    C5MLAdmissionTicket tickets[C5ML_EVENT_LIMIT];
} C5MLAdmissionFrame;
static inline int c5mlCaptureAdmission(C5MLAdmissionBus *bus,C5MLAdmissionFrame *frame){
    unsigned epoch=__atomic_load_n(&bus->epoch,__ATOMIC_ACQUIRE);
    if(frame){frame->epoch=epoch;frame->count=0;}
    if(epoch&1u)return 0;
    unsigned serial=__atomic_load_n(&bus->topic.serial,__ATOMIC_ACQUIRE);
    unsigned n=__atomic_load_n(&bus->topic.extent,__ATOMIC_ACQUIRE);
    for(unsigned i=0;i<n;i++){
        C5MLRecipient r=c5mlRecipientAt(&bus->topic,i);
        if(!r.subscription || r.serial>serial)continue;
        const C5MLAdmissionClient *c=c5mlAcquireRecipient(r);
        if(!c)continue;
        unsigned room=c->room();
        c5mlReleaseRecipient(r);
        if(room){
            if(!frame)return 1;
            frame->tickets[frame->count++]=(C5MLAdmissionTicket){r,room};
        }
    }
    return frame && frame->count!=0;
}

// Resolve a verified identity at most once per request. Do not retain it
// across events. Role checks stay live, including at the final decision.
typedef struct {
    const C5MLJoin *source;
    unsigned low,high;
    int checked,valid;
} C5MLPeer;
static inline int c5mlIsHost(void *p){
    const C5MLJoin *q=((C5MLPeer *)p)->source;
    return q->isHost(q->context)==1;
}
static inline int c5mlVerifiedID(void *context,unsigned *low,unsigned *high){
    C5MLPeer *p=context;
    if(!low || !high || !c5mlIsHost(p))return 0;
    if(!p->checked){
        p->checked=1;
        p->valid=p->source->getVerifiedSteamID(p->source->context,&p->low,&p->high)==1;
    }
    if(!p->valid)return 0;
    *low=p->low;
    *high=p->high;
    return 1;
}
static inline int c5mlAdmissionDecision(C5MLAdmissionBus *bus,const C5MLAdmissionFrame *frame,
                                        const C5MLJoin *request){
    if(!request || request->size!=sizeof *request || !request->isHost || !request->getVerifiedSteamID ||
       !frame->count || frame->count>C5ML_EVENT_LIMIT ||
       frame->epoch!=__atomic_load_n(&bus->epoch,__ATOMIC_ACQUIRE) ||
       bus->service->status(0,0,0)!=C5ML_NETWORK_READY)return C5ML_CONTINUE;
    C5MLPeer peer={request,0,0,0,0};
    C5MLJoin q={sizeof q,&peer,c5mlIsHost,c5mlVerifiedID};
    unsigned votes[C5ML_EVENT_LIMIT],count=0;
    for(unsigned i=0;i<frame->count;i++){
        if(frame->epoch!=__atomic_load_n(&bus->epoch,__ATOMIC_ACQUIRE))return C5ML_CONTINUE;
        const C5MLAdmissionTicket *t=&frame->tickets[i];
        const C5MLAdmissionClient *c=c5mlAcquireRecipient(t->recipient);
        if(!c)continue;
        if(c->room()==t->room && c->decide(&q)==C5ML_REFUSE)votes[count++]=i;
        c5mlReleaseRecipient(t->recipient);
    }
    if(!count || !c5mlIsHost(&peer) || bus->service->status(0,0,0)!=C5ML_NETWORK_READY)
        return C5ML_CONTINUE;
    // A listener can retire while a later callback is still running.
    // Revalidate every veto independently. Never short-circuit delivery.
    for(unsigned i=0;i<count;i++){
        const C5MLAdmissionTicket *t=&frame->tickets[votes[i]];
        const C5MLAdmissionClient *c=c5mlAcquireRecipient(t->recipient);
        if(!c)continue;
        int valid=c->room()==t->room;
        c5mlReleaseRecipient(t->recipient);
        if(valid && frame->epoch==__atomic_load_n(&bus->epoch,__ATOMIC_ACQUIRE))return C5ML_REFUSE;
    }
    return C5ML_CONTINUE;
}
