// Owned by the loader. No path, export name or digest is accepted from Lua.
// A slot is stable even when the catalog reuses a target for a new revision.
#include "ModuleRuntime.h"
int _fltused=0;
API Handle __stdcall LoadLibraryW(const W *);
SYS FreeLibrary(Handle);
API void *lua_newuserdata(VM *,U);
API int lua_setmetatable(VM *,int);
extern int luaopen_Civ5HostGuard(VM *);
extern U HG_StartupState(void);
static U roomSerial,serving;
static int admissionStart(void){
    if(HG_StartupState()!=C5ML_NETWORK_READY)return 0;
    __atomic_store_n(&serving,1,__ATOMIC_RELEASE);
    return 1;
}
static void admissionIdle(void){__atomic_store_n(&serving,0,__ATOMIC_RELEASE);}
static U admissionStatus(U *seen,U *resolved,U *denied){
    (void)seen;(void)resolved;(void)denied;
    return __atomic_load_n(&serving,__ATOMIC_ACQUIRE)?HG_StartupState():5;
}
static U nextRoom(void){return c5mlNextRoom(&roomSerial);}
static const C5MLAdmissionService service={sizeof service,C5ML_ADMISSION_ABI,admissionStatus,nextRoom};
C5MLAdmissionBus admissionBus={.topic={.activate=admissionStart,.idle=admissionIdle},.service=&service};

typedef struct {
    C5MLRuntime runtime; // first member, shared with the stop closure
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
        if(s->runtime.joinTopic)c5mlEndSubscription(&s->runtime.join);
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
    C5MLBindAdmissionFn bind=(C5MLBindAdmissionFn)GetProcAddress(s->image,"C5MLBindAdmission");
    if(!init){releaseImage(s);return failOpen(L,"api");}
    int provider=0;
    if(bind){
        lua_pushcclosure(L,luaopen_Civ5HostGuard,0);
        if(lua_pcall(L,0,1,0) || lua_type(L,-1)!=TABLE || HG_StartupState()!=C5ML_NETWORK_READY){
            releaseImage(s);return failOpen(L,"network");
        }
        provider=lua_gettop(L);
        lua_getfield(L,provider,"HostGuardNetwork");
        if(lua_type(L,-1)!=FUNCTION){releaseImage(s);return failOpen(L,"network");}
    }
    int n=c5mlOpenVM(&s->runtime,L,init,stopInstance,&admissionBus,bind);
    if(!n){releaseImage(s);return failOpen(L,bind?"network":"api");}
    if(provider){
        lua_pushvalue(L,provider+1);
        lua_setfield(L,-3,"HostGuardNetwork");
    }
    ownInstance(L,s);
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
    if(s->flags&16){
        str(L,"method",s->method);integer(L,"expected",s->expected);
        lua_pushstring(L,"reopen");lua_pushinteger(L,(int)t);lua_pushinteger(L,(int)s->ticket);
        lua_pushcclosure(L,openInstance,2);lua_rawset(L,-3);
    }else integer(L,"scripts",1);
    return 1;
}
