// Test-only Lua module. No game dependencies outside the Lua 5.1 API.
typedef struct lua_State VM;
typedef int (__cdecl *Function)(VM *);
__declspec(dllimport) void __cdecl lua_createtable(VM *, int, int);
__declspec(dllimport) void __cdecl lua_pushinteger(VM *, int);
__declspec(dllimport) void __cdecl lua_pushstring(VM *, const char *);
__declspec(dllimport) void __cdecl lua_pushcclosure(VM *, Function, int);
__declspec(dllimport) void __cdecl lua_rawset(VM *, int);

static int calls;
static int version(VM *L) { lua_pushinteger(L, 1); return 1; }
static int ping(VM *L) { lua_pushinteger(L, ++calls); return 1; }
__declspec(dllexport) int __cdecl luaopen_Civ5TestAddon(VM *L) {
    lua_createtable(L, 0, 2);
    lua_pushstring(L, "TestAddonVersion");
    lua_pushcclosure(L, version, 0);
    lua_rawset(L, -3);
    lua_pushstring(L, "Ping");
    lua_pushcclosure(L, ping, 0);
    lua_rawset(L, -3);
    return 1;
}
