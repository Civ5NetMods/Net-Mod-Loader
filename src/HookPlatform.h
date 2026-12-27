#pragma once
#include "Hooks.h"
static int c5mlValidEntry(const C5MLHook *h,void *expected){
    CivPage page,code;
    Handle image=GetModuleHandleW(0),self=0;
    if(!image || ((U)h->entry&3) ||
       VirtualQuery(h->entry,&page,sizeof page)!=sizeof page || page.allocation!=image ||
       page.type!=0x1000000 || page.protect!=2 || page.state!=0x1000 ||
       VirtualQuery(h->original,&code,sizeof code)!=sizeof code || code.allocation!=image ||
       code.type!=0x1000000 || code.protect!=0x20 || code.state!=0x1000 ||
       __atomic_load_n(h->entry,__ATOMIC_ACQUIRE)!=expected)return 0;
    return GetModuleHandleExW(5,&c5mlValidEntry,&self) && self==&__ImageBase;
}
static int c5mlValidTarget(const C5MLHook *h){return c5mlValidEntry(h,h->original);}
#define C5ML_VALID_BRIDGE(h,bridge) c5mlValidEntry((h),(bridge))
static int c5mlExchange(void **entry,void *from,void *to){
    U old,discard;
    if(!VirtualProtect(entry,sizeof *entry,4,&old))return 0;
    int ok=old==2 && __atomic_compare_exchange_n(entry,&from,to,0,__ATOMIC_ACQ_REL,__ATOMIC_ACQUIRE);
    return VirtualProtect(entry,sizeof *entry,old,&discard) && ok;
}
#include "HookSlots.h"
