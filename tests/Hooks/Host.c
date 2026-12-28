typedef unsigned U;
typedef void *Handle;
typedef struct {void *base,*allocation;U initial,size,state,protect,type;} CivPage;
extern unsigned char __ImageBase;
#define WIN __declspec(dllimport)
WIN void *__stdcall LoadLibraryA(const char *);
WIN int __stdcall FreeLibrary(void *);
WIN void *__stdcall GetProcAddress(void *,const char *);
WIN void *__stdcall GetModuleHandleA(const char *);
WIN void *__stdcall GetModuleHandleW(const unsigned short *);
WIN int __stdcall GetModuleHandleExW(U,const void *,void **);
WIN U __stdcall VirtualQuery(const void *,CivPage *,U);
WIN int __stdcall VirtualProtect(void *,U,U,U *);
#include "HookPlatform.h"
WIN void __stdcall ExitProcess(U);
WIN void *__stdcall CreateEventA(void*,int,int,const char*);
WIN int __stdcall SetEvent(void*);
WIN U __stdcall WaitForSingleObject(void*,U);
WIN void *__stdcall CreateThread(void*,U,U(__stdcall *)(void*),void*,U,U*);
WIN int __stdcall CloseHandle(void*);
static void *entered,*go;
static U buf[2],fallback;
static int host=1;
static void __thiscall original1(void *p,U x){if(p==buf)fallback=x;}
static int __thiscall original3(void *p,void *a,const void *b,U n){
    if(p!=&host)return -99;
    if(!b&&!n)return -1;
    return (U)a+n;
}
static void waitpoint(void){
    SetEvent(entered);
    if(WaitForSingleObject(go,5000))ExitProcess(201);
}

static C5MLVoid1 volatile saved1;
static C5MLInt3 volatile saved3;
static U __stdcall run(void *p){(void)p;saved1(buf,999);return 0;}
typedef struct {
    C5MLLifetime life;
    C5MLBindings bindings;
    void *dll;
} Module;
static Module a={.life=C5ML_LIFETIME_INIT},b={.life=C5ML_LIFETIME_INIT};
#define CHECK(x) if(!(x))ExitProcess(__LINE__)
#define TRY(x) saved3(&host,(void*)(x),buf,16)
static int step,observed;
static int __thiscall original0(void *self){
    CHECK(self==&step);
    return ++step;
}
static int observe(C5MLCall *f){
    CHECK(f->self==&step && f->result==(U)step);
    observed=step;
    f->result=99;
    return 1;
}
static void __thiscall originalPair(void *self,void *object,U value){
    CHECK(self==&step && object==buf);
    observed=(int)value;
}
static int consumePair(C5MLCall *f){
    CHECK(f->self==&step && f->args[0]==(U)buf && f->caller);
    if(f->args[1]==2)return 1;
    ++f->args[1];
    return 0;
}
static void __thiscall originalWords(void *self,void *object,U a,U b){
    CHECK(self==&step && object==buf);
    observed=(int)(a*10+b);
}
static int consumeWords(C5MLCall *f){
    CHECK(f->self==&step && f->args[0]==(U)buf && f->caller && f->args[2]==7);
    if(f->args[1]==2)return 1;
    ++f->args[2];
    return 0;
}
#pragma section(".rdata$lab",read)
__declspec(allocate(".rdata$lab")) static void *volatile table[]={original1,original3,original0,originalPair,originalWords};
static C5MLHook one={C5ML_VOID_WORD,(void**)&table[0],original1,0};
static C5MLHook three={C5ML_INT_PTR_PTR_WORD,(void**)&table[1],original3,0};
static const C5MLHooks *bind(Module *m,C5MLHook *h,const char *name){
    m->dll=LoadLibraryA(name);
    CHECK(m->dll);
    C5MLBindHooksFn fn=GetProcAddress(m->dll,"C5MLBindHooks");
    CHECK(fn);
    const C5MLHookService service={sizeof service,C5ML_HOOK_ABI,h,0};
    return fn(&service);
}
static int closeModule(Module *m){
    if(!c5mlDrain(&m->life,m->life.generation))return 0;
    CHECK(c5mlDetach(&m->bindings));
    return FreeLibrary(m->dll);
}
#include "Shared.h"
#include "Timing.h"
void start(void){
    const C5MLHooks *second=bind(&b,&three,"B.dll");
    CHECK(c5mlAttach(&b.bindings,&b.life,second));
    saved3=table[1];
    CHECK(TRY(123)==139 && c5mlPublish(&b.life));
    CHECK(TRY(123)==-1 && TRY(124)==88);
    host=0;CHECK(TRY(123)==139);host=1;
    C5MLRecipient stale={0};
    for(U i=0;i<100;i++){
        const C5MLHooks *first=bind(&a,&one,"A.dll");
        C5MLHook pair[]={*first->items,*second->items};
        C5MLHooks conflict={sizeof conflict,C5ML_HOOK_ABI,2,pair,0};
        CHECK(!c5mlAttach(&a.bindings,&a.life,&conflict));
        CHECK(table[0]==original1 && table[1]==saved3 && !a.bindings.count);
        CHECK(c5mlAttach(&a.bindings,&a.life,first));
        saved1=table[0];
        CHECK(saved1!=original1 && c5mlPublish(&a.life));
        CHECK(!c5mlAcquireRecipient(stale));
        stale=c5mlRecipientAt(&a.bindings.links[0].route->topic,0);
        fallback=0;
        for(U j=1;j<=10000;j++)saved1(buf,1000+j);
        CHECK(buf[0]==11000 && !fallback && TRY(123)==-1);
        entered=CreateEventA(0,0,0,0);go=CreateEventA(0,0,0,0);
        buf[1]=(U)waitpoint;
        void *worker=CreateThread(0,0,run,0,0,0);
        CHECK(worker && !WaitForSingleObject(entered,5000));
        CHECK(!closeModule(&a) && GetModuleHandleA("A.dll"));
        saved1(buf,444);CHECK(fallback==444);
        CHECK(SetEvent(go)&&!WaitForSingleObject(worker,5000));
        CHECK(buf[0]==999 && closeModule(&a) && !GetModuleHandleA("A.dll"));
        saved1(buf,555);CHECK(fallback==555 && TRY(123)==-1);
        CHECK(table[0]==original1 && c5mlValidTarget(&one));
        CHECK(CloseHandle(worker)&&CloseHandle(entered)&&CloseHandle(go));
    }
    CHECK(closeModule(&b)&&!GetModuleHandleA("B.dll")&&TRY(123)==139);
    CHECK(table[1]==original3 && c5mlValidTarget(&three));
    C5MLHook post={C5ML_AFTER_INT0,(void**)&table[2],original0,observe};
    C5MLHooks set={sizeof set,C5ML_HOOK_ABI,1,&post,0};
    CHECK(c5mlAttach(&a.bindings,&a.life,&set));
    C5MLInt0 saved0=table[2];
    CHECK(saved0(&step)==1 && !observed);
    CHECK(c5mlPublish(&a.life));
    CHECK(saved0(&step)==2 && observed==2);
    CHECK(c5mlDrain(&a.life,a.life.generation) && c5mlDetach(&a.bindings));
    CHECK(table[2]==original0 && saved0(&step)==3 && observed==2);
    C5MLHook pair={C5ML_VOID_PTR_WORD,(void**)&table[3],originalPair,consumePair};
    set.items=&pair;
    CHECK(c5mlAttach(&a.bindings,&a.life,&set));
    C5MLVoid2 savedPair=table[3];
    savedPair(&step,buf,1);
    CHECK(observed==1 && c5mlPublish(&a.life));
    savedPair(&step,buf,2);
    CHECK(observed==1);
    savedPair(&step,buf,3);
    CHECK(observed==4 && c5mlDrain(&a.life,a.life.generation) && c5mlDetach(&a.bindings));
    savedPair(&step,buf,5);
    CHECK(observed==5 && table[3]==originalPair);
    C5MLHook words={C5ML_VOID_PTR_WORD_WORD,(void**)&table[4],originalWords,consumeWords};
    set.items=&words;
    CHECK(c5mlAttach(&a.bindings,&a.life,&set));
    C5MLVoid3 savedWords=table[4];
    savedWords(&step,buf,1,7);
    CHECK(observed==17 && c5mlPublish(&a.life));
    savedWords(&step,buf,2,7);
    CHECK(observed==17);
    savedWords(&step,buf,3,7);
    CHECK(observed==38 && c5mlDrain(&a.life,a.life.generation) && c5mlDetach(&a.bindings));
    savedWords(&step,buf,5,7);
    CHECK(observed==57 && table[4]==originalWords);
    sharedCases();
    timing();
    ExitProcess(0);
}
