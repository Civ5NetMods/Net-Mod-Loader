// Public Host Guard ABI only. Block a real filter invocation inside a
// synthetic host callback to exercise retirement with a reader in flight.
#ifndef MANAGED
#include "HostGuard.h"
typedef int (__cdecl *Join)(const HG_Attempt *);
#endif
API Handle __stdcall CreateEventW(Handle,int,int,const W *);
API Handle __stdcall CreateThread(Handle,U,U (__stdcall *)(Handle),Handle,U,U *);
API int __stdcall SetEvent(Handle);
API U __stdcall WaitForSingleObject(Handle,U);
API int __stdcall GetExitCodeThread(Handle,U *);
typedef struct {U generation,account; int host,slow,replay;} Peer;
static Handle entered,resume,thread;
static Peer pending;
static int role(void *p){
    Peer *peer=p;
    if(peer->slow && !--peer->slow && (!SetEvent(entered) || WaitForSingleObject(resume,15000)))return 0;
    return peer->host;
}
static int identity(void *p,U *low,U *high){
#ifdef MANAGED
    __atomic_fetch_add(&resolved,1,__ATOMIC_RELAXED);
#endif
    *low=((Peer *)p)->account;
    *high=0x01100001;
    return 1;
}
static U __stdcall evaluate(Handle context){
    Peer *peer=context;
#ifdef MANAGED
    C5MLAdmissionFrame current;
    if(!peer->replay)c5mlCaptureAdmission(&admissionBus,&current);
    C5MLJoin req={sizeof req,peer,role,identity};
    return (U)dispatchPeer(peer->replay?&saved:&current,&req);
#else
    if(!c5mlEnter(&runtime.lifetime,peer->generation))return 2;
    Join join=(Join)GetProcAddress(image,"HG_OnJoinAttempt");
    HG_Attempt req={sizeof req,peer,role,identity};
    int decision=join?join(&req):-1;
    c5mlLeave(&runtime.lifetime);
    return (U)decision;
#endif
}
#ifdef MANAGED
extern int testAdmissionProvider(const C5MLJoin *q);
static int viaProvider(VM *L){
    Peer peer={0,(U)lua_tointeger(L,1),lua_tointeger(L,2),0,0};
    C5MLJoin req={sizeof req,&peer,role,identity};
    return result(L,testAdmissionProvider(&req));
}
#endif
static int attempt(VM *L){
    Peer peer={runtime.current,(U)lua_tointeger(L,1),lua_tointeger(L,2),0,lua_tointeger(L,3)};
    return result(L,(int)evaluate(&peer));
}
static int beginSlowPeer(VM *L){
    if(thread)return result(L,0);
    int at=lua_tointeger(L,2);
    pending=(Peer){runtime.current,(U)lua_tointeger(L,1),1,at>0?at:1,0};
    entered=CreateEventW(0,1,0,0);
    resume=CreateEventW(0,1,0,0);
    if(!entered || !resume)return result(L,0);
    thread=CreateThread(0,0,evaluate,&pending,0,0);
    return result(L,thread && !WaitForSingleObject(entered,3000));
}
static int finishSlowPeer(VM *L){
    U decision;
    if(!thread || !SetEvent(resume) || WaitForSingleObject(thread,3000) ||
       !GetExitCodeThread(thread,&decision))return result(L,-1);
    CloseHandle(thread);CloseHandle(entered);CloseHandle(resume);
    thread=entered=resume=0;
    return result(L,(int)decision);
}
