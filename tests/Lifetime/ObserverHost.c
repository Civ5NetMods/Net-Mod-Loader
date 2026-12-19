#include "ObserverFixture.h"
#define API __declspec(dllimport)
#include "LiveGuard.h"
#include "ModuleRuntime.h"
#include "AdmissionSlot.h"
API Handle __stdcall GetModuleHandleW(const W *);
API Handle __stdcall LoadLibraryW(const W *);
API int __stdcall FreeLibrary(Handle);
API Function __stdcall GetProcAddress(Handle,const char *);
extern C5MLAdmissionBus admissionBus;
static C5MLRuntime observer=C5ML_RUNTIME_INIT;
static Handle image;
int observerPresent(VM *L){
    lua_pushinteger(L,GetModuleHandleW(TEST_WIDE)!=0);
    return 1;
}
static int dispose(void){
    if(image && !FreeLibrary(image))return 0;
    image=0;
    return GetModuleHandleW(TEST_WIDE)==0;
}
static int stopObserver(VM *L){
    int state=c5mlCloseVM(&observer,(U)lua_tointeger(L,UP1),0);
    if(state==C5ML_CLOSED_VM){
        if(dispose())c5mlReleased(&observer);
        else state=-2;
    }
    lua_pushinteger(L,state);
    return 1;
}
static int failedInit(VM *L){(void)L;return 0;}
static const C5MLAdmissionClient *invalidABI(const C5MLAdmissionService *s){
    (void)s;
    static const C5MLAdmissionClient wrong={.size=sizeof wrong,.abi=C5ML_ADMISSION_ABI+1};
    return &wrong;
}
int startObserver(VM *L){
    if(observer.current || image || GetModuleHandleW(TEST_WIDE))return 0;
    Handle file=verifiedFixture();
    if(!file)return 0;
    image=LoadLibraryW(TEST_WIDE);
    CloseHandle(file);
    if(!image)return 0;
    C5MLBindAdmissionFn bind=(C5MLBindAdmissionFn)GetProcAddress(image,"C5MLBindAdmission");
    Function init=GetProcAddress(image,"luaopen_Observer");
    if(lua_tointeger(L,1)==1)init=failedInit;
    if(lua_tointeger(L,1)==2)bind=invalidABI;
    int n=c5mlOpenVM(&observer,L,init,stopObserver,&admissionBus,bind);
    if(!n)dispose();
    return n;
}
