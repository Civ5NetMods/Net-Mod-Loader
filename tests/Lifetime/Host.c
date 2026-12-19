// Standalone x86 lab only. Paths and digests are fixed at build time.
// The game and Steam are never started. A foreign process cannot install the
// Host Guard network provider. Exercise its public filter with synthetic peers.
#include "Fixture.h"
#include "ModuleLifetime.h"
#define API __declspec(dllimport)
#include "LiveGuard.h"
#include "ModuleRuntime.h"
int _fltused=0;
API Handle __stdcall GetModuleHandleW(const W *);
API Handle __stdcall LoadLibraryW(const W *);
API int __stdcall FreeLibrary(Handle);
API Function __stdcall GetProcAddress(Handle,const char *);
static C5MLRuntime runtime=C5ML_RUNTIME_INIT;
static Handle image,other;
static int result(VM *L,int n){lua_pushinteger(L,n);return 1;}
static int present(VM *L){return result(L,GetModuleHandleW(TEST_WIDE)!=0);}
static int retain(VM *L){
    if(!other && runtime.child)other=LoadLibraryW(TEST_WIDE);
    return result(L,other!=0);
}
static int release(VM *L){
    if(!other || !FreeLibrary(other))return result(L,0);
    other=0;
    return result(L,1);
}
static void method(VM *L,const char *name,Function callback){
    lua_pushcclosure(L,callback,0);
    lua_setfield(L,-2,name);
}
#ifdef MANAGED
#include "Service.h"
#endif
static int dispose(void){
    if(image && !FreeLibrary(image))return 0;
    image=0;
    return GetModuleHandleW(TEST_WIDE)==0;
}
// -2 indicates another Windows owner. Poll on later frames.
static int stopInstance(U generation){
    int status=c5mlCloseVM(&runtime,generation,REQUIRE_IDLE);
    if(status!=C5ML_CLOSED_VM)return status;
    if(!dispose())return -2;
    c5mlReleased(&runtime);
    return 1;
}
static int stop(VM *L){
    return result(L,stopInstance((U)lua_tointeger(L,UP1)));
}
#ifdef MANAGED
API void *lua_newuserdata(VM *,U);
API int lua_setmetatable(VM *,int);
API void lua_rawset(VM *,int);
static U orphan;
// A pinned service survives a lost parent VM. Closing an old VM must
// never end the lobby of an instance started by another parent.
static int parentGone(VM *L){
    U id=*(U *)lua_touserdata(L,1);
    if(!id || id!=runtime.current)return 0;
    if(runtime.joinTopic)c5mlEndSubscription(&runtime.join);
    if(stopInstance(id)!=1)orphan=id;
    return 0;
}
static void rememberOwner(VM *L){
    // One sentinel per parent VM. A replaced sentinel is generation-checked.
    lua_pushlightuserdata(L,&orphan);
    U *owner=lua_newuserdata(L,sizeof *owner);
    *owner=runtime.current;
    lua_createtable(L,0,1);
    method(L,"__gc",parentGone);
    lua_setmetatable(L,-2);
    lua_rawset(L,-10000);
}
#endif
static int start(VM *L){
#ifdef MANAGED
    if(orphan && orphan==runtime.current && stopInstance(orphan)!=1)return 0;
    orphan=0;
#endif
    if(runtime.current || image || GetModuleHandleW(TEST_WIDE))return 0;
    Handle file=verifiedFixture();
    if(!file)return 0;
    image=LoadLibraryW(TEST_WIDE);
    CloseHandle(file);
    if(!image)return 0;
    C5MLAdmissionBus *bus=0;
#ifdef MANAGED
    bus=&admissionBus;
#endif
    C5MLBindAdmissionFn bind=(C5MLBindAdmissionFn)GetProcAddress(image,"C5MLBindAdmission");
    int count=c5mlOpenVM(&runtime,L,GetProcAddress(image,TEST_OPEN),stop,bus,bind);
    if(!count)dispose();
#ifdef MANAGED
    else if(pinned)rememberOwner(L);
#endif
    return count;
}

#ifdef GUARD_TEST
#include "Peer.h"
#endif
__declspec(dllexport) int luaopen_LifetimeLab(VM *L){
    lua_createtable(L,0,8);
    method(L,"start",start);
    method(L,"present",present);
    method(L,"retain",retain);
    method(L,"release",release);
#ifdef GUARD_TEST
#ifdef MANAGED
    method(L,"abandon",abandon);
    method(L,"capture",capture);
    method(L,"viaProvider",viaProvider);
    method(L,"sourceCounts",sourceCounts);
    method(L,"startObserver",startObserver);
    method(L,"observerPresent",observerPresent);
    method(L,"setAvailable",setAvailable);
    method(L,"pinTestHost",pinTestHost);
#endif
    method(L,"attempt",attempt);
    method(L,"beginSlowPeer",beginSlowPeer);
    method(L,"finishSlowPeer",finishSlowPeer);
#endif
    return 1;
}
