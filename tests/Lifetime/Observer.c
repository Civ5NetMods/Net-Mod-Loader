// Disposable second subscriber. It uses only the public admission ABI.
#include "Admission.h"
typedef struct lua_State VM;
__declspec(dllimport) void lua_pushinteger(VM *,int);
__declspec(dllimport) int lua_tointeger(VM *,int);
__declspec(dllimport) void lua_createtable(VM *,int,int);
__declspec(dllimport) void lua_pushcclosure(VM *,int (__cdecl *)(VM *),int);
__declspec(dllimport) void lua_setfield(VM *,int,const char *);
static const C5MLAdmissionService *source;
static unsigned roomID,calls,last;
static int vote;
static unsigned room(void){return __atomic_load_n(&roomID,__ATOMIC_ACQUIRE);}
static void endRoom(void){__atomic_store_n(&roomID,0,__ATOMIC_RELEASE);}
static int observe(const C5MLJoin *q){
    unsigned low=0,high=0;
    if(q->isHost(q->context)!=1 || q->getVerifiedSteamID(q->context,&low,&high)!=1)return C5ML_CONTINUE;
    __atomic_store_n(&last,low,__ATOMIC_RELAXED);
    __atomic_fetch_add(&calls,1,__ATOMIC_RELEASE);
    return __atomic_load_n(&vote,__ATOMIC_ACQUIRE);
}
static const C5MLAdmissionClient client={sizeof client,C5ML_ADMISSION_ABI,room,observe,endRoom};
__declspec(dllexport) const C5MLAdmissionClient *__cdecl C5MLBindAdmission(const C5MLAdmissionService *s){
    if(!s || s->abi!=C5ML_ADMISSION_ABI || s->size!=sizeof *s || !s->nextRoom || source)return 0;
    source=s;
    return &client;
}
static int publish(VM *L){
    __atomic_store_n(&vote,lua_tointeger(L,1),__ATOMIC_RELEASE);
    __atomic_store_n(&roomID,source->nextRoom(),__ATOMIC_RELEASE);
    return 0;
}
static int stats(VM *L){
    lua_pushinteger(L,(int)__atomic_load_n(&calls,__ATOMIC_ACQUIRE));
    lua_pushinteger(L,(int)__atomic_load_n(&last,__ATOMIC_RELAXED));
    return 2;
}
__declspec(dllexport) int luaopen_Observer(VM *L){
    if(!source)return 0;
    lua_createtable(L,0,2);
    lua_pushcclosure(L,publish,0);lua_setfield(L,-2,"publish");
    lua_pushcclosure(L,stats,0);lua_setfield(L,-2,"stats");
    return 1;
}
