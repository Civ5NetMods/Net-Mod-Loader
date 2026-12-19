// Isolated test host for our own Test Addon. Never linked into the installer.
// The parent Lua VM gets wrappers, never a native function from the child.
#include "Fixture.h"
typedef struct lua_State VM;
typedef int (__cdecl *Function)(VM *);
#define API __declspec(dllimport)
#ifdef TEST_HASH
#include "LiveGuard.h"
#endif
API VM *luaL_newstate(void);
API void luaL_openlibs(VM *);
API int luaL_loadstring(VM *,const char *);
API int lua_pcall(VM *,int,int,int);
API void lua_close(VM *);
API void lua_createtable(VM *,int,int);
API void lua_getfield(VM *,int,const char *);
API void lua_setfield(VM *,int,const char *);
API void lua_pushinteger(VM *,int);
API int lua_tointeger(VM *,int);
API void lua_pushcclosure(VM *,Function,int);
API void lua_pushvalue(VM *,int);
API void lua_settop(VM *,int);
API void *lua_newuserdata(VM *,unsigned);
API void *lua_touserdata(VM *,int);
API int lua_setmetatable(VM *,int);
API int lua_type(VM *,int);
API void *__stdcall GetModuleHandleW(const unsigned short *);
enum { NUMBER=3, TABLE=5, FIRST_UPVALUE=-10003 }; // Lua 5.1 lua_upvalueindex(1)
typedef struct { VM *child; } Instance;
static void dispose(Instance *instance){
    VM *child=instance->child;
    instance->child=0;
    if(child)lua_close(child);
}
static int finalize(VM *L){
    dispose(lua_touserdata(L,1));
    return 0;
}
static int stop(VM *L){
    dispose(lua_touserdata(L,FIRST_UPVALUE));
    return 0;
}
static int forward(VM *L,const char *name){
    Instance *instance=lua_touserdata(L,FIRST_UPVALUE);
    VM *child=instance->child;
    if(!child)return 0;
    lua_getfield(child,1,name);
    if(lua_pcall(child,0,1,0) || lua_type(child,2)!=NUMBER){
        lua_settop(child,1);
        return 0;
    }
    int value=lua_tointeger(child,2);
    lua_settop(child,1);
    lua_pushinteger(L,value);
    return 1;
}
static int ping(VM *L){return forward(L,"Ping");}
static int version(VM *L){return forward(L,"TestAddonVersion");}
static void method(VM *L,const char *name,Function callback){
    lua_pushvalue(L,-2);
    lua_pushcclosure(L,callback,1);
    lua_setfield(L,-2,name);
}
static int start(VM *L){
    Instance *instance=lua_newuserdata(L,sizeof *instance);
    instance->child=0;
    lua_createtable(L,0,1);
    lua_pushcclosure(L,finalize,0);
    lua_setfield(L,-2,"__gc");
    lua_setmetatable(L,-2);
    VM *child=luaL_newstate();
    if(!child)return 0;
    instance->child=child;
    luaL_openlibs(child);
#ifdef TEST_HASH
    Handle file=verifiedFixture();
    if(!file){dispose(instance);return 0;}
#endif
    int failed=luaL_loadstring(child,"return assert(package.loadlib([==[" TEST_DLL "]==],'luaopen_Civ5TestAddon'))()") ||
               lua_pcall(child,0,1,0) || lua_type(child,1)!=TABLE;
#ifdef TEST_HASH
    CloseHandle(file);
#endif
    if(failed){
        dispose(instance);
        return 0;
    }
    lua_createtable(L,0,3);
    method(L,"Ping",ping);
    method(L,"TestAddonVersion",version);
    method(L,"Stop",stop);
    return 1;
}
static int present(VM *L){
    lua_pushinteger(L,GetModuleHandleW(L"Civ5TestAddon.dll")!=0);
    return 1;
}
__declspec(dllexport) int luaopen_TestAddonLab(VM *L){
    lua_createtable(L,0,2);
    lua_pushcclosure(L,start,0);
    lua_setfield(L,-2,"start");
    lua_pushcclosure(L,present,0);
    lua_setfield(L,-2,"present");
    return 1;
}
