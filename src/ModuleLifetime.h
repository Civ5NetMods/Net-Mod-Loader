#pragma once
// A slot lives in the loader, longer than every client (including stale Lua
// wrappers). One owner thread publishes and retires it. Workers never touch
// Lua. Readers must enter BEFORE reading any pointer into a module and leave
// only after returning to loader code. Never recycle a generation.
typedef struct {
    unsigned state, generation;
} C5MLLifetime;

#define C5ML_CLOSED 0x80000000u
#define C5ML_LIFETIME_INIT {C5ML_CLOSED,0}

static inline unsigned c5mlPublish(C5MLLifetime *slot){
    if(__atomic_load_n(&slot->state,__ATOMIC_ACQUIRE)!=C5ML_CLOSED)return 0;
    unsigned last=__atomic_load_n(&slot->generation,__ATOMIC_RELAXED);
    if(last==0xffffffffu)return 0;
    __atomic_store_n(&slot->generation,last+1,__ATOMIC_RELAXED);
    __atomic_store_n(&slot->state,0,__ATOMIC_RELEASE);
    return last+1;
}
static inline void c5mlLeave(C5MLLifetime *slot){
    __atomic_fetch_sub(&slot->state,1,__ATOMIC_RELEASE);
}
static inline int c5mlEnter(C5MLLifetime *slot,unsigned generation){
    unsigned n=__atomic_load_n(&slot->state,__ATOMIC_RELAXED);
    do {
        if(n>=C5ML_CLOSED-1)return 0;
    } while(!__atomic_compare_exchange_n(&slot->state,&n,n+1,0,__ATOMIC_ACQUIRE,__ATOMIC_RELAXED));
    // Check after acquiring: retirement and a new start can race a caller.
    if(generation==__atomic_load_n(&slot->generation,__ATOMIC_RELAXED))return 1;
    c5mlLeave(slot);
    return 0;
}
// Owner only. Nonblocking: retry on another frame if readers are returning.
static inline int c5mlDrain(C5MLLifetime *slot,unsigned generation){
    if(!generation || generation!=__atomic_load_n(&slot->generation,__ATOMIC_RELAXED))return 0;
    unsigned previous=__atomic_fetch_or(&slot->state,C5ML_CLOSED,__ATOMIC_ACQ_REL);
    return !(previous & ~C5ML_CLOSED);
}
