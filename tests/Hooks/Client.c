#include "Hooks.h"
typedef unsigned U;
static int handle(C5MLCall *f){
    if(!f->caller)return 0;
#ifdef FIRST
    U *value=f->self;
    *value=f->args[0];
    if(*value==999)((void (*)(void))value[1])();
    return 1;
#else
    if(f->args[0]==123 && *(U*)f->self)f->args[1]=f->args[2]=0;
    if(f->args[0]==124){f->result=88;return 1;}
    return 0;
#endif
}
__declspec(dllexport) const C5MLHooks *C5MLBindHooks(const C5MLHookService *service){
    static C5MLHook item;
    static const C5MLHooks set={sizeof set,C5ML_HOOK_ABI,1,&item,0};
    item=*(C5MLHook *)service->image;
    item.handle=handle;
    return &set;
}
