#pragma once
// Historical admission fixture. Each test host owns one runtime.
#include "ModuleRuntime.h"
#include "AdmissionSlot.h"
static C5MLTopic *legacyTopic;
static C5MLSubscription legacyJoin;
static int c5mlUnbindEvents(void){
    if(legacyTopic && !c5mlUnsubscribe(legacyTopic,&legacyJoin))return 0;
    legacyTopic=0;
    return 1;
}

static int legacyClose(C5MLRuntime *r,unsigned generation,int idle){
    int code=c5mlCloseVM(r,generation,idle);
    if(code==C5ML_CLOSED_VM && !c5mlUnbindEvents())return C5ML_DRAINING;
    return code;
}
static int c5mlOpenVM(C5MLRuntime *r,VM *L,Function init,Function stop,
                      C5MLAdmissionBus *bus,C5MLBindAdmissionFn bind){
    if(r->current || legacyTopic || !init || !stop)return 0;
    if(bind){
        if(!legacyJoin.lifetime)legacyJoin.lifetime=&r->lifetime;
        if(!bus || !c5mlAttachAdmission(bus,&legacyJoin,bind))return 0;
        legacyTopic=&bus->topic;
    }
    int n=c5mlInitVM(r,L,init,stop);
    if(!n)c5mlUnbindEvents();
    return n;
}
