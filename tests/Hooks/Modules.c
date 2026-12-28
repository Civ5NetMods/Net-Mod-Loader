// Read the installed PE as non-executable data. Never call any game methods.
#include "Hooks.h"
#include "C5MLCompatibility.h"
typedef unsigned U;
typedef unsigned short W;
#define WIN __declspec(dllimport)
WIN void __stdcall ExitProcess(U);
WIN U __stdcall GetEnvironmentVariableW(const W *,W *,U);
WIN void *__stdcall LoadLibraryW(const W *);
WIN int __stdcall FreeLibrary(void *);
WIN void *__stdcall GetProcAddress(void *,const char *);
WIN void *__stdcall CreateFileW(const W *,U,U,void *,U,U,void *);
WIN void *__stdcall CreateFileMappingW(void *,void *,U,U,U,const W *);
WIN void *__stdcall MapViewOfFileEx(void *,U,U,U,U,void *);
WIN int __stdcall UnmapViewOfFile(void *);
WIN int __stdcall CloseHandle(void *);
#define CHECK(x) if(!(x))ExitProcess(__LINE__)
static W name[1024];
static W *path(const W *var){
    U n=GetEnvironmentVariableW(var,name,1024);
    CHECK(n && n<1024);
    return name;
}
WIN int __stdcall VirtualProtect(void *,U,U,U *);
typedef unsigned char Byte;
static U word(const Byte *b){return b[0]|(U)b[1]<<8|(U)b[2]<<16|(U)b[3]<<24;}
// SEC_IMAGE_NO_EXECUTE views have no runtime relocations. Apply HIGHLOW to
// private, non-executable copies of the mapped pages for the installed builds.
static void relocate(Byte *base){
    U offset=word(base+60);
    CHECK(offset<2048);
    Byte *pe=base+offset;
    U size=word(pe+80),delta=(U)base-word(pe+52);
    CHECK(size>=4096 && size<=0x10000000);
    if(!delta)return;
    U p=word(pe+160),n=word(pe+164);
    CHECK(n && n<=size && p<=size-n);
    while(n){
        CHECK(n>=8);
        U page=word(base+p),length=word(base+p+4);
        CHECK(page<=size-4096 && !(page&4095) && length>=8 && length<=n && !(length&1));
        U old,span=4096;
        CHECK(VirtualProtect(base+page,4096,8,&old));
        for(U j=8;j<length;j+=2){
            U item=base[p+j]|(U)base[p+j+1]<<8;
            if(!(item>>12))continue;
            CHECK((item>>12)==3 && page+(item&4095)<=size-4);
            if((item&4095)>4092){
                span=4097;
                CHECK(VirtualProtect(base+page,span,8,&old));
            }
            Byte *q=base+page+(item&4095);
            U addr=word(q)+delta;
            for(U b=0;b<4;b++)q[b]=(Byte)(addr>>(b*8));
        }
        CHECK(VirtualProtect(base+page,span,2,&old));
        n-=length;p+=length;
    }
}

// The fixture can change only its private non-executable view. Validate
// equality here. The loader's production page checks run in tests/Hooks.
static int c5mlValidTarget(const C5MLHook *h){return *h->entry==h->original;}
#define C5ML_VALID_BRIDGE(h,bridge) (*(h)->entry==(bridge))
static int c5mlExchange(void **entry,void *from,void *to){
    U old,discard;
    CHECK(VirtualProtect(entry,4,8,&old));
    CHECK(*entry==from);
    *entry=to;
    CHECK(VirtualProtect(entry,4,old,&discard));
    return 1;
}
#include "HookSlots.h"
typedef struct { C5MLLifetime life; C5MLBindings bindings; void *dll; } TestModule;
#include "Modules.inc"
#define COUNT (sizeof names/sizeof names[0])
static TestModule mods[COUNT],observer;
static C5MLHook probes[COUNT][C5ML_MAX_HOOKS];
static C5MLRule rules[COUNT][C5ML_MAX_HOOKS];
static U expected[COUNT];
static int passive(C5MLCall *f){(void)f;return 0;}
static void load(U k,void *data,int legacy){
    TestModule *m=mods+k;
    m->dll=LoadLibraryW(path(files[k]));
    CHECK(m->dll);
    C5MLBindHooksV2Fn shared=GetProcAddress(m->dll,"C5MLBindHooksV2");
    C5MLBindHooksFn exclusive=GetProcAddress(m->dll,"C5MLBindHooks");
    if(legacyOnly){
        CHECK(!shared);
        // A managed DLL with only Lua exports needs no native hook service.
        if(!exclusive){CHECK(c5mlPublish(&m->life));return;}
        legacy=1;
    }else CHECK(exclusive && shared);
    if(legacy){
        C5MLHookService service={sizeof service,C5ML_HOOK_ABI,data,0};
        const C5MLHooks *h=exclusive(&service);
        CHECK(h && c5mlAttachLegacy(&m->bindings,&m->life,h,names[k]));
        expected[k]=h->count;
        // Only keep the EXE slot and original. No pointers into the DLL.
        for(U j=0;j<h->count;j++){
            probes[k][j]=h->items[j];
            probes[k][j].handle=passive;
            rules[k][j].phase=h->items[j].shape==C5ML_AFTER_INT0?C5ML_OBSERVE_AFTER:C5ML_OBSERVE_BEFORE;
        }
    }else{
        C5MLHookServiceV2 service={sizeof service,C5ML_SHARED_ABI,data,0};
        CHECK(!shared(0) && !shared(&service));
        service.original=c5mlOriginal;
        const C5MLHooksV2 *h=shared(&service);
        CHECK(h && h->count==expected[k]);
        CHECK(c5mlAttachV2(&m->bindings,&m->life,h,names[k]));
        C5MLCanYieldFn query=GetProcAddress(m->dll,"C5MLCanYield");
        for(U j=0;j<m->bindings.count;j++)m->bindings.links[j].canYield=query;
        CHECK(m->bindings.count==h->count);
        for(U j=0;j<h->count;j++){
            const C5MLHook *p=&probes[k][j];
            CHECK(h->items[j].entry==p->entry && h->items[j].original==p->original && h->items[j].shape==p->shape);
        }
    }
    CHECK(c5mlPublish(&m->life));
}
static void unload(TestModule *m){
    CHECK(c5mlDrain(&m->life,m->life.generation));
    CHECK(c5mlDetach(&m->bindings));
    if(m->dll){CHECK(FreeLibrary(m->dll));m->dll=0;}
}
static void intact(void){
    for(U i=0;i<sizeof routes/sizeof routes[0];i++){
        const C5MLRoute *r=&routes[i];
        if(r->entry)CHECK(*r->entry==(r->topic.extent?r->bridge:r->original));
    }
}
void start(void){
    void *file=CreateFileW(path(L"TEST_PROFILE"),0x80000000,1,0,3,0,0);
    CHECK(file!=(void*)-1);
    void *map=CreateFileMappingW(file,0,0x11000002,0,0,0); // SEC_IMAGE_NO_EXECUTE | PAGE_READONLY
    CHECK(map);
    void *data=MapViewOfFileEx(map,4,0,0,0,0);
    CHECK(data);
    relocate(data);
    void *lua=LoadLibraryW(path(L"TEST_LUA"));
    CHECK(lua);
    observer.life.state=C5ML_CLOSED;
    for(U k=0;k<COUNT;k++){
        mods[k].life.state=C5ML_CLOSED;
        load(k,data,1);unload(mods+k);intact();
        if(legacyOnly)continue;
        // Preoccupy every slot, forcing discovery through the loader resolver.
        C5MLHooksV2 watch={sizeof watch,C5ML_SHARED_ABI,expected[k],probes[k],0,rules[k],0};
        CHECK(c5mlAttachV2(&observer.bindings,&observer.life,&watch,"Observer"));
        CHECK(c5mlPublish(&observer.life));
        load(k,data,0);intact();
        unload(&observer);intact();
        unload(mods+k);intact();
    }
    for(U flip=0;flip<2;flip++){
        for(U j=0;j<COUNT;j++)load(flip?COUNT-1-j:j,data,0);
        intact();
        for(U k=0;k<COUNT;k++){
            unload(mods+k);intact();
            load(k,data,0);intact();
        }
        for(U j=0;j<COUNT;j++){unload(mods+(flip?j:COUNT-1-j));intact();}
    }
    CHECK(FreeLibrary(lua) && UnmapViewOfFile(data) && CloseHandle(map) && CloseHandle(file));
    ExitProcess(0);
}
