#pragma once
// Lifetime controller for trusted Lua 5.1 modules. File verification,
// loading and final OS release belong to the owner. Every slot has a stable
// address until the parent VM and all native callers are gone.
#include "AdmissionSlot.h"
typedef struct lua_State VM;
typedef int (__cdecl *Function)(VM *);
__declspec(dllimport) VM *luaL_newstate(void);
__declspec(dllimport) void lua_close(VM *);
__declspec(dllimport) int lua_checkstack(VM *,int);
__declspec(dllimport) int lua_gettop(VM *);
__declspec(dllimport) void lua_settop(VM *,int);
__declspec(dllimport) int lua_type(VM *,int);
__declspec(dllimport) int lua_tointeger(VM *,int);
__declspec(dllimport) double lua_tonumber(VM *,int);
__declspec(dllimport) const char *lua_tolstring(VM *,int,unsigned *);
__declspec(dllimport) void lua_pushinteger(VM *,int);
__declspec(dllimport) void lua_pushnumber(VM *,double);
__declspec(dllimport) void lua_pushnil(VM *);
__declspec(dllimport) void lua_pushboolean(VM *,int);
__declspec(dllimport) int lua_toboolean(VM *,int);
__declspec(dllimport) void lua_pushlstring(VM *,const char *,unsigned);
__declspec(dllimport) void lua_pushcclosure(VM *,Function,int);
__declspec(dllimport) void lua_pushvalue(VM *,int);
__declspec(dllimport) void lua_getfield(VM *,int,const char *);
__declspec(dllimport) void lua_setfield(VM *,int,const char *);
__declspec(dllimport) int lua_next(VM *,int);
__declspec(dllimport) int lua_pcall(VM *,int,int,int);
__declspec(dllimport) void lua_createtable(VM *,int,int);
enum { NIL=0, BOOL=1, NUMBER=3, STRING=4, TABLE=5, FUNCTION=6, UP1=-10003, UP2=-10004, UP3=-10005 };

__declspec(dllimport) void lua_pushlightuserdata(VM *,void *);
__declspec(dllimport) void *lua_touserdata(VM *,int);
typedef struct {
    C5MLLifetime lifetime;
    VM *child;
    unsigned current;
    int closing;
    C5MLSubscription join;
    C5MLTopic *joinTopic;
} C5MLRuntime;
#define C5ML_RUNTIME_INIT {.lifetime=C5ML_LIFETIME_INIT}
enum { C5ML_STALE=-3, C5ML_BUSY=-1, C5ML_DRAINING=0, C5ML_CLOSED_VM=1 };

static int c5mlScalar(VM *from,int i,VM *to){
    switch(lua_type(from,i)){
    case NIL: lua_pushnil(to);break;
    case BOOL: lua_pushboolean(to,lua_toboolean(from,i));break;
    case NUMBER: lua_pushnumber(to,lua_tonumber(from,i));break;
    case STRING:{
        unsigned n;
        const char *s=lua_tolstring(from,i,&n);
        if(n>65536)return 0;
        lua_pushlstring(to,s,n);
        break;
    }
    default:return 0;
    }
    return 1;
}
// Never copy a function pointer, table or userdata across VM boundaries.
static int c5mlDispatch(VM *L){
    C5MLRuntime *runtime=lua_touserdata(L,UP2);
    VM *child=runtime->child;
    int argc=lua_gettop(L);
    if(argc>12)return 0;
    lua_settop(child,1);
    lua_getfield(child,1,lua_tolstring(L,UP1,0));
    for(int i=1;i<=argc;i++)if(!c5mlScalar(L,i,child))return 0;
    if(lua_pcall(child,argc,-1,0))return 0;
    int count=lua_gettop(child)-1;
    if(count>12)return 0;
    for(int i=2;i<=count+1;i++)if(!c5mlScalar(child,i,L))return 0;
    return count;
}
static int c5mlForward(VM *L){
    C5MLRuntime *runtime=lua_touserdata(L,UP1);
    unsigned generation=(unsigned)lua_tointeger(L,UP2);
    int argc=lua_gettop(L);
    if(argc>12 || !lua_checkstack(L,argc+3))return 0;
    lua_pushvalue(L,UP3);
    lua_pushlightuserdata(L,runtime);
    lua_pushcclosure(L,c5mlDispatch,2);
    for(int i=1;i<=argc;i++)lua_pushvalue(L,i);
    if(!c5mlEnter(&runtime->lifetime,generation))return 0;
    int failed=lua_pcall(L,argc,-1,0);
    lua_settop(runtime->child,1);
    c5mlLeave(&runtime->lifetime);
    return failed?0:lua_gettop(L)-argc;
}
static int c5mlUnbindEvents(C5MLRuntime *r){
    if(r->joinTopic && !c5mlUnsubscribe(r->joinTopic,&r->join))return 0;
    r->joinTopic=0;
    return 1;
}
static int c5mlCloseVM(C5MLRuntime *r,unsigned generation,int requireIdle){
    if(!r->current || generation!=r->current)return C5ML_STALE;
    VM *child=r->child;
    if(!r->closing){
        lua_getfield(child,1,"C5MLCanToggle");
        int ready=lua_type(child,2)==NIL && !requireIdle;
        if(lua_type(child,2)==FUNCTION && !lua_pcall(child,0,1,0))
            ready=lua_type(child,2)==NUMBER && lua_tonumber(child,2)==1;
        lua_settop(child,1);
        if(!ready)return C5ML_BUSY;
        r->closing=1;
    }
    if(!c5mlDrain(&r->lifetime,generation))return C5ML_DRAINING;
    if(child){lua_close(child);r->child=0;}
    return c5mlUnbindEvents(r)?C5ML_CLOSED_VM:C5ML_DRAINING;
}
// Call only after the owner confirms the previous image has gone.
static void c5mlReleased(C5MLRuntime *r){
    r->current=0;
    r->closing=0;
}
static int c5mlInitVM(C5MLRuntime *r,VM *L,Function init,Function stop){
    if(r->current || !init)return 0;
    VM *child=luaL_newstate();
    if(!child)return 0;
    lua_pushcclosure(child,init,0);
    if(lua_pcall(child,0,1,0) || lua_type(child,1)!=TABLE){lua_close(child);return 0;}
    r->child=child;
    r->current=c5mlPublish(&r->lifetime);
    if(!r->current){lua_close(child);r->child=0;return 0;}
    lua_createtable(L,0,12);
    lua_pushnil(child);
    while(lua_next(child,1)){
        if(lua_type(child,2)==STRING){
            const char *key=lua_tolstring(child,2,0);
            if(lua_type(child,3)==FUNCTION){
                lua_pushlightuserdata(L,r);
                lua_pushinteger(L,(int)r->current);
                c5mlScalar(child,2,L);
                lua_pushcclosure(L,c5mlForward,3);
                lua_setfield(L,-2,key);
            }else if(c5mlScalar(child,3,L))lua_setfield(L,-2,key);
        }
        lua_settop(child,2);
    }
    lua_pushinteger(L,(int)r->current);
    lua_pushlightuserdata(L,r);
    lua_pushcclosure(L,stop,2);
    return 2;
}

// The owner supplies optional exports only from an already verified image.
// Register before initialization, publish only after successful entry, and
// retire every subscription on failed startup or normal shutdown.
static int c5mlOpenVM(C5MLRuntime *r,VM *L,Function init,Function stop,
                      C5MLAdmissionBus *bus,C5MLBindAdmissionFn bind){
    if(r->current || r->joinTopic || !init || !stop)return 0;
    if(bind){
        if(!r->join.lifetime)r->join.lifetime=&r->lifetime;
        if(!bus || !c5mlAttachAdmission(bus,&r->join,bind))return 0;
        r->joinTopic=&bus->topic;
    }
    int n=c5mlInitVM(r,L,init,stop);
    if(!n)c5mlUnbindEvents(r);
    return n;
}
