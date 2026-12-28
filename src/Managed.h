// Owned by the loader. No path, export name or digest is accepted from Lua.
// A slot is stable even when the catalog reuses a target for a new revision.
#include "ModuleRuntime.h"
#include "HookPlatform.h"
#include "C5MLCompatibility.h"
static int c5mlMatchesExe(const B digest[32]){
    W path[LIMIT];
    U n=GetModuleFileNameW(0,path,LIMIT);
    if(!n || n>=LIMIT || !digest)return 0;
    Handle f=file(path);
    if(f==BAD)return 0;
    Crypto c={0,0};
    int ok=BCryptOpenAlgorithmProvider(&c.hash,shaName,0,0)>=0 && verifyOpen(&c,f,digest);
    if(c.hash)BCryptCloseAlgorithmProvider(c.hash,0);
    CloseHandle(f);
    return ok;
}
int _fltused=0;
API Handle __stdcall LoadLibraryW(const W *);
SYS FreeLibrary(Handle);
API void *lua_newuserdata(VM *,U);
API int lua_setmetatable(VM *,int);
typedef struct {
    C5MLRuntime runtime; // first member, shared with the stop closure
    C5MLBindings hooks;
    Handle image;
    U ticket,version,flags,expected,orphan;
    W path[LIMIT];
    char base[LIMIT],symbol[48],method[48];
    B digest[32];
} Instance;
static Instance instances[MAX_TARGETS];
typedef struct {Instance *instance; U generation;} Owner;

static int releaseImage(Instance *s){
    if(s->image && !FreeLibrary(s->image))return 0;
    s->image=0;
    return !GetModuleHandleW(s->path);
}
static int closeInstance(Instance *s,U generation){
    int code=c5mlCloseVM(&s->runtime,generation,1);
    if(code!=C5ML_CLOSED_VM)return code;
    if(!c5mlDetach(&s->hooks))return C5ML_DRAINING;
    if(!releaseImage(s))return -2;
    c5mlReleased(&s->runtime);
    return 1;
}
static int stopInstance(VM *L){
    Instance *s=lua_touserdata(L,UP2);
    lua_pushinteger(L,closeInstance(s,(U)lua_tointeger(L,UP1)));
    return 1;
}
static int ownerGone(VM *L){
    Owner *o=lua_touserdata(L,1);
    Instance *s=o->instance;
    if(o->generation && o->generation==s->runtime.current){
        if(s->hooks.ownerGone && !s->runtime.closing)s->hooks.ownerGone();
        if(closeInstance(s,o->generation)!=1)s->orphan=o->generation;
    }
    return 0;
}
static void ownInstance(VM *L,Instance *s){
    lua_pushlightuserdata(L,s);
    Owner *o=lua_newuserdata(L,sizeof *o);
    o->instance=s;o->generation=s->runtime.current;
    lua_createtable(L,0,1);
    lua_pushcclosure(L,ownerGone,0);lua_setfield(L,-2,"__gc");
    lua_setmetatable(L,-2);lua_rawset(L,-10000);
}
static int failOpen(VM *L,const char *reason){
    lua_pushnil(L);lua_pushstring(L,reason);return 2;
}
static unsigned compatibility(Instance *s){
    if(!s->image)return C5ML_COMPAT_UNKNOWN;
    C5MLCompatibilityFn fn=(C5MLCompatibilityFn)GetProcAddress(s->image,"C5MLCompatibility");
    unsigned code=fn?fn():C5ML_COMPAT_UNKNOWN;
    return code<=C5ML_COMPAT_NONE?code:C5ML_COMPAT_UNKNOWN;
}
// Only retain the stable owner and generation in Lua. A callback kept by an
// old menu must never enter a new revision or a DLL that has been unloaded.
static int readCompatibility(VM *L){
    Instance *s=lua_touserdata(L,UP1);
    U generation=(U)lua_tointeger(L,UP2);
    if(!c5mlEnter(&s->runtime.lifetime,generation))return 0;
    unsigned code=compatibility(s);
    c5mlLeave(&s->runtime.lifetime);
    lua_pushinteger(L,(int)code);
    return 1;
}
// Copy labels while the signed module is resident. No native pointers in Lua.
static void pushConflicts(VM *L,Instance *s){
    C5MLGroupNameFn name=(C5MLGroupNameFn)GetProcAddress(s->image,"C5MLGroupName");
    lua_createtable(L,0,0);
    int n=0;
    for(U i=0;i<16;i++)if(s->hooks.blocked[i]){
        lua_createtable(L,0,4);
        str(L,"owner",s->hooks.blocked[i]);integer(L,"group",i);
        if(name)for(int ru=0;ru<2;ru++){
            const char *text=name(i,ru);
            if(!text)continue;
            U j=0;
            while(j<192 && text[j] && (B)text[j]>=32 && text[j]!='[' && text[j]!=']')++j;
            if(j && j<192 && !text[j])str(L,ru?"ru":"en",text);
        }
        lua_rawseti(L,-2,++n);
    }
}
static int openInstance(VM *L){
    U t=(U)lua_tointeger(L,UP1);
    Instance *s=instances+t;
    if(s->ticket!=(U)lua_tointeger(L,UP2) || s->version!=targets[t].installed ||
       !(s->flags&16))return failOpen(L,"integrity");
    if(s->orphan && s->orphan==s->runtime.current && closeInstance(s,s->orphan)!=1)return failOpen(L,"busy");
    s->orphan=0;
    if(s->runtime.current || s->image || GetModuleHandleW(s->path))return failOpen(L,"busy");
    Handle h=file(s->path);
    if(h==BAD)return failOpen(L,"integrity");
    Crypto c={0,0};
    int valid=BCryptOpenAlgorithmProvider(&c.hash,shaName,0,0)>=0 && verifyOpen(&c,h,s->digest);
    if(c.hash)BCryptCloseAlgorithmProvider(c.hash,0);
    if(valid)s->image=LoadLibraryW(s->path);
    CloseHandle(h);
    if(!s->image)return failOpen(L,valid?"dll":"integrity");
    if(GetModuleHandleW(s->path)!=s->image){releaseImage(s);return failOpen(L,"integrity");}
    Function init=(Function)GetProcAddress(s->image,s->symbol);
    if(!init){releaseImage(s);return failOpen(L,"api");}
    C5MLBindHooksV2Fn shared=(C5MLBindHooksV2Fn)GetProcAddress(s->image,"C5MLBindHooksV2");
    C5MLBindHooksFn bind=(C5MLBindHooksFn)GetProcAddress(s->image,"C5MLBindHooks");
    if(shared || bind){
        int described,attached;
        const char *id=s->symbol+sizeof("luaopen_Civ5")-1;
        if(shared){
            const C5MLHookServiceV2 service={sizeof service,C5ML_SHARED_ABI,GetModuleHandleW(0),c5mlOriginal};
            const C5MLHooksV2 *hooks=shared(&service);
            described=hooks!=0;
            attached=c5mlAttachV2(&s->hooks,&s->runtime.lifetime,hooks,id);
            if(attached){
                C5MLCanYieldFn query=(C5MLCanYieldFn)GetProcAddress(s->image,"C5MLCanYield");
                for(unsigned i=0;i<s->hooks.count;i++)s->hooks.links[i].canYield=query;
            }
        }else{
            const C5MLHookService service={sizeof service,C5ML_HOOK_ABI,GetModuleHandleW(0),c5mlMatchesExe};
            const C5MLHooks *hooks=bind(&service);
            described=hooks!=0;
            attached=c5mlAttachLegacy(&s->hooks,&s->runtime.lifetime,hooks,id);
        }
        if(!attached){
            int unsupported=!described && compatibility(s)==C5ML_COMPAT_NONE;
            if(s->hooks.conflict){
                failOpen(L,"hookConflict");lua_pushstring(L,s->hooks.conflict);
                pushConflicts(L,s);
                releaseImage(s);
                return 4;
            }
            releaseImage(s);return failOpen(L,unsupported?"incompatible":described?"hookInvalid":"api");
        }
    }
    int n=c5mlInitVM(&s->runtime,L,init,stopInstance);
    if(!n){
        int unsupported=compatibility(s)==C5ML_COMPAT_NONE;
        c5mlDetach(&s->hooks);
        releaseImage(s);
        return failOpen(L,unsupported?"incompatible":"api");
    }
    if(GetProcAddress(s->image,"C5MLCompatibility")){
        lua_pushlightuserdata(L,s);
        lua_pushinteger(L,(int)s->runtime.current);
        lua_pushcclosure(L,readCompatibility,2);
        lua_setfield(L,-3,"C5MLCompatibility"); // api, stop, callback
    }
    ownInstance(L,s);
    if((shared || bind) && s->hooks.conflict){pushConflicts(L,s);return n+1;}
    return n;
}
// Only the full, signed helper scan may publish a controller. UI-only rescans
// must not invalidate a running module, including a disabled one.
static int rememberInstance(U t,U version,U flags){
    if(!t || t>=MAX_TARGETS)return 0;
    Instance *s=instances+t;
    // Activating a different mod also scans disabled instances. Keep their
    // existing reopen closures valid unless the verified package changed.
    if(s->ticket && s->version==version && s->flags==flags && (flags&16)){
        U i=0;
        while(i<32 && s->digest[i]==manifest[148+i])i++;
        if(i==32){
            i=0;
            while(s->base[i] && s->base[i]==ascii[i])i++;
            if(s->base[i]==ascii[i])return 1;
        }
    }
    if(s->runtime.current || s->image)return 0;
    if(s->ticket==0xffffffffu)return 0;
    s->ticket++;s->version=version;s->flags=flags;
    if(!(flags&16) && (flags&1))return 1;
    if(!s->runtime.lifetime.generation)s->runtime.lifetime.state=C5ML_CLOSED;
    U i=0;
    do{s->base[i]=ascii[i];}while(ascii[i++]);
    if(!(flags&1))return 1;
    char prefix[]="luaopen_Civ5";
    W stem[40]=L"Civ5";
    for(i=0;prefix[i];i++)s->symbol[i]=prefix[i];
    for(U j=0;j<32;j++){
        char ch=(char)manifest[20+j];
        s->symbol[i+j]=ch;stem[4+j]=(W)ch;
        if(!ch)break;
    }
    for(i=0;i<32;i++)s->digest[i]=manifest[148+i];
    for(i=0;i<48;i++)s->method[i]=(char)manifest[100+i];
    s->expected=num(manifest+16);
    return concat(s->path,folder,stem,L".dll");
}
static void retireInstance(U t){
    if(t && t<MAX_TARGETS){
        instances[t].version=0;
        instances[t].flags=0;
    }
}
static int controller(VM *L,U t){
    if(!t || t>=MAX_TARGETS)return 0;
    Instance *s=instances+t;
    if(!s->ticket || targets[t].installed!=s->version || (!(s->flags&16) && (s->flags&1)))return 0;
    lua_createtable(L,0,8);
    integer(L,"version",s->version);str(L,"base",s->base);
    integer(L,"Session",s->flags&2);integer(L,"Lobby",s->flags&4);
    integer(L,"InGame",s->flags&32);
    if(s->flags&16){
        str(L,"method",s->method);integer(L,"expected",s->expected);
        lua_pushstring(L,"reopen");lua_pushinteger(L,(int)t);lua_pushinteger(L,(int)s->ticket);
        lua_pushcclosure(L,openInstance,2);lua_rawset(L,-3);
    }else integer(L,"scripts",1);
    return 1;
}
