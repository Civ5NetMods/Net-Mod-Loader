// An isolated source of join events. No game, Steam, or plugin-specific ABI.
#include "AdmissionSlot.h"
static U seen,resolved,denied,serviceState=C5ML_NETWORK_READY;
static U registered,activations,idles,active;
static int pinRequested,pinned;
API int __stdcall GetModuleHandleExW(U,const W *,Handle *);
static int activate(void){
    if(__atomic_load_n(&serviceState,__ATOMIC_ACQUIRE)!=C5ML_NETWORK_READY)return 0;
    if(!registered){
        if(pinRequested){
            Handle owner=0;
            if(!GetModuleHandleExW(5,(const W *)&registered,&owner) || !owner)return 0;
            pinned=1;
        }
        ++registered;
    }
    ++activations;
    __atomic_store_n(&active,1,__ATOMIC_RELEASE);
    return 1;
}
static void idle(void){
    __atomic_store_n(&active,0,__ATOMIC_RELEASE);
    ++idles;
}
static U status(U *s,U *r,U *d){
    if(s)*s=__atomic_load_n(&seen,__ATOMIC_RELAXED);
    if(r)*r=__atomic_load_n(&resolved,__ATOMIC_RELAXED);
    if(d)*d=__atomic_load_n(&denied,__ATOMIC_RELAXED);
    if(!__atomic_load_n(&active,__ATOMIC_ACQUIRE))return 5;
    return __atomic_load_n(&serviceState,__ATOMIC_ACQUIRE);
}
static unsigned roomSerial;
static unsigned nextRoom(void){return c5mlNextRoom(&roomSerial);}
static const C5MLAdmissionService service={sizeof service,C5ML_ADMISSION_ABI,status,nextRoom};
C5MLAdmissionBus admissionBus={.topic={.activate=activate,.idle=idle},.service=&service};
static int abandon(VM *L){
    (void)L;
    c5mlEndAdmissionRoom(&admissionBus);
    return 0;
}
static int setAvailable(VM *L){
    __atomic_store_n(&serviceState,lua_tointeger(L,1)?C5ML_NETWORK_READY:8,__ATOMIC_RELEASE);
    return 0;
}
static C5MLAdmissionFrame saved;
static int capture(VM *L){
    return result(L,c5mlCaptureAdmission(&admissionBus,&saved));
}
static int dispatchPeer(const C5MLAdmissionFrame *frame,const C5MLJoin *q){
    if(!frame->count || status(0,0,0)!=C5ML_NETWORK_READY)return 0;
    __atomic_fetch_add(&seen,1,__ATOMIC_RELAXED);
    int decision=c5mlAdmissionDecision(&admissionBus,frame,q);
    if(decision)__atomic_fetch_add(&denied,1,__ATOMIC_RELAXED);
    return decision;
}
static int pinTestHost(VM *L){
    // Arm the isolated process. Only the first subscription activates it.
    pinRequested=1;
    return result(L,!registered || pinned);
}
static int sourceCounts(VM *L){
    lua_pushinteger(L,(int)registered);
    lua_pushinteger(L,(int)activations);
    lua_pushinteger(L,(int)idles);
    lua_pushinteger(L,(int)__atomic_load_n(&active,__ATOMIC_ACQUIRE));
    lua_pushinteger(L,(int)__atomic_load_n(&resolved,__ATOMIC_RELAXED));
    return 5;
}
extern int startObserver(VM *);
extern int observerPresent(VM *);
