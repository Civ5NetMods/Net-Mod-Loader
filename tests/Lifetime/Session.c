// Local integration build. Only accepts the signed fixture whose path,
// length and SHA-256 are fixed by the test build. No path argument from Lua.
#include "Fixture.h"
#define API __declspec(dllimport)
#include "LiveGuard.h"
#include "ModuleRuntime.h"
int _fltused=0;
API Handle __stdcall GetModuleHandleW(const W *);
API Handle __stdcall LoadLibraryW(const W *);
API int __stdcall FreeLibrary(Handle);
API Function __stdcall GetProcAddress(Handle,const char *);
API void *lua_newuserdata(VM *,U);
API int lua_setmetatable(VM *,int);
API void lua_rawset(VM *,int);
API void lua_pushstring(VM *,const char *);

// The provider object and its initialization contract are unchanged.
extern int luaopen_Civ5HostGuard(VM *);
extern U HG_StartupState(void);
static C5MLRuntime runtime=C5ML_RUNTIME_INIT;
static Handle image;
static U orphan,serial,enabled;
static int activate(void){
    if(HG_StartupState()!=C5ML_NETWORK_READY)return 0;
    __atomic_store_n(&enabled,1,__ATOMIC_RELEASE);
    return 1;
}
static void idle(void){__atomic_store_n(&enabled,0,__ATOMIC_RELEASE);}
static U status(U *seen,U *resolved,U *denied){
    // Full counters are read through the resident provider's original Lua API.
    (void)seen;(void)resolved;(void)denied;
    return __atomic_load_n(&enabled,__ATOMIC_ACQUIRE)?HG_StartupState():5;
}
static U nextRoom(void){return c5mlNextRoom(&serial);}
static const C5MLAdmissionService service={sizeof service,C5ML_ADMISSION_ABI,status,nextRoom};
C5MLAdmissionBus admissionBus={.topic={.activate=activate,.idle=idle},.service=&service};

static int dispose(void){
    if(image && !FreeLibrary(image))return 0;
    image=0;
    return GetModuleHandleW(TEST_WIDE)==0;
}
static int stopInstance(U generation){
    int code=c5mlCloseVM(&runtime,generation,1);
    if(code!=C5ML_CLOSED_VM)return code;
    if(!dispose())return -2;
    c5mlReleased(&runtime);
    return 1;
}
static int stop(VM *L){
    lua_pushinteger(L,stopInstance((U)lua_tointeger(L,UP1)));
    return 1;
}
static int parentGone(VM *L){
    U id=*(U *)lua_touserdata(L,1);
    if(id && id==runtime.current){
        if(runtime.joinTopic)c5mlEndSubscription(&runtime.join);
        if(stopInstance(id)!=1)orphan=id;
    }
    return 0;
}
static void rememberOwner(VM *L){
    lua_pushlightuserdata(L,&orphan);
    U *owner=lua_newuserdata(L,sizeof *owner);
    *owner=runtime.current;
    lua_createtable(L,0,1);
    lua_pushcclosure(L,parentGone,0);
    lua_setfield(L,-2,"__gc");
    lua_setmetatable(L,-2);
    lua_rawset(L,-10000);
}
static int fail(VM *L,const char *reason){
    lua_pushnil(L);
    lua_pushstring(L,reason);
    return 2;
}
__declspec(dllexport) int luaopen_C5MLSession(VM *L){
    if(orphan && orphan==runtime.current && stopInstance(orphan)!=1)return fail(L,"busy");
    orphan=0;
    if(runtime.current || image || GetModuleHandleW(TEST_WIDE))return fail(L,"busy");
    Handle file=verifiedFixture();
    if(!file)return fail(L,"integrity");
    image=LoadLibraryW(TEST_WIDE);
    CloseHandle(file);
    if(!image)return fail(L,"dll");
    C5MLBindAdmissionFn bind=(C5MLBindAdmissionFn)GetProcAddress(image,"C5MLBindAdmission");
    Function init=GetProcAddress(image,"luaopen_Civ5HostGuard");
    if(!bind || !init){dispose();return fail(L,"api");}
    lua_pushcclosure(L,luaopen_Civ5HostGuard,0);
    if(lua_pcall(L,0,1,0) || lua_type(L,-1)!=TABLE || HG_StartupState()!=C5ML_NETWORK_READY){
        dispose();return fail(L,"network");
    }
    int provider=lua_gettop(L);
    lua_getfield(L,provider,"HostGuardNetwork");
    if(lua_type(L,-1)!=FUNCTION){dispose();return fail(L,"network");}
    int n=c5mlOpenVM(&runtime,L,init,stop,&admissionBus,bind);
    if(!n){dispose();return fail(L,"network");}
    // Forward counters on the parent VM. This function belongs to the
    // resident service and is never a pointer into a retired module.
    lua_pushvalue(L,provider+1);
    lua_setfield(L,-3,"HostGuardNetwork");
    rememberOwner(L);
    return n;
}
