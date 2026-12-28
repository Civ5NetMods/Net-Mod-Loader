// Included from Host.c. The same read-only slot survives both load orders.
static Module c={.life=C5ML_LIFETIME_INIT},d={.life=C5ML_LIFETIME_INIT},e={.life=C5ML_LIFETIME_INIT};
static unsigned order,mask,postCount,seenResult,seenStatus;
static unsigned yieldOK,cooperativeCalls;
static int allow(C5MLHandler handler){CHECK(handler);return yieldOK;}
static int cooperate(C5MLCall *f){
    C5MLCooperative *c=(C5MLCooperative *)f;
    CHECK(c->available==yieldOK && f->args[2]==20);
    ++cooperativeCalls;
    c->available=1; // cannot reverse a veto
    f->result=750;
    return 1;
}
static void granted(unsigned groups){mask=groups;}
static int readFirst(C5MLCall *f){
    CHECK(f->args[2]==16);
    order=10*order+1;f->args[2]=111;f->result=999;return 1;
}
static int readSecond(C5MLCall *f){
    CHECK(f->args[2]==16);
    order=10*order+2;return 0;
}
static int change(C5MLCall *f){
    CHECK(f->args[2]==16);
    order=10*order+3;f->args[1]=0;f->args[2]=20;
    if(f->args[0]==42){f->result=900;return 1;}
    return 0;
}
static int replace(C5MLCall *f){
    CHECK(f->args[1]==(U)buf && f->args[2]==20);
    order=10*order+4;
    if(f->args[0]==43){f->result=800;return 1;}
    return 0;
}
static int after(C5MLCall *f){
    C5MLAfter *result=(C5MLAfter*)f;
    seenStatus=result->outcome;seenResult=f->result;
    ++postCount;order=10*order+5;f->result=777;
    return 1;
}
static void unbindShared(Module *m){
    CHECK(c5mlDrain(&m->life,m->life.generation) && c5mlDetach(&m->bindings));
}
static void sharedCases(void){
    // Exercise two real DLLs using the legacy callback signature and v2 rules.
    for(unsigned swap=0;swap<2;swap++){
        const C5MLHooks *first=bind(&a,&one,"A.dll"),*second=bind(&b,&one,"B.dll");
        const C5MLRule ra={C5ML_OBSERVE_BEFORE,0,0,0},rb={C5ML_FILTER,0,0,0};
        const C5MLHooksV2 set[]={{sizeof *set,2,1,first->items,0,&ra,0},
                                {sizeof *set,2,1,second->items,0,&rb,0}};
        Module *m[]={&a,&b};
        for(U j=0;j<2;j++){
            U k=j^swap;
            CHECK(c5mlAttachV2(&m[k]->bindings,&m[k]->life,set+k,k?"B":"A"));
            CHECK(c5mlPublish(&m[k]->life));
        }
        saved1=table[0];buf[0]=fallback=0;
        saved1(buf,124);CHECK(buf[0]==124 && !fallback);
        saved1(buf,200);CHECK(buf[0]==200 && fallback==200);
        C5MLRoute *r=a.bindings.links[0].route;
        CHECK(r->entry==(void**)&table[0]);
        CHECK(r->original==original1);
        CHECK(r->bridge==saved1);
        CHECK(__atomic_load_n(r->entry,__ATOMIC_ACQUIRE)==r->bridge);
        unsigned (*volatile original)(unsigned,unsigned)=c5mlOriginal;
        CHECK(original((U)&table[0],(U)saved1)==(U)original1);
        CHECK(original((U)&table[1],(U)saved1)==(U)saved1);
        CHECK(original((U)&table[0],123)==123);
        CHECK(!c5mlAttach(&c.bindings,&c.life,first) && c.bindings.conflict);
        CHECK(closeModule(m[swap]) && table[0]==saved1);
        saved1(buf,124);CHECK(swap?(fallback==124):(buf[0]==200 && fallback==200));
        CHECK(closeModule(m[!swap]) && table[0]==original1);
        CHECK(original((U)&table[0],(U)saved1)==(U)saved1);
        saved1(buf,222);CHECK(fallback==222);
    }
    C5MLHook h[]={three,three,three,three,three};
    h[0].handle=readSecond;h[1].handle=readFirst;h[2].handle=change;
    h[3].handle=replace;h[4].handle=after;
    C5MLRule rules[]={{1,8,0,0},{1,8,0,0},{2,0,4,0},{3,99,0,0},{4,0,0,0}};
    Module *all[]={&a,&b,&c,&d,&e};
    const char *names[]={"B","A","Filter","Owner","Post"};
    for(U j=0;j<5;j++){
        C5MLHooksV2 set={sizeof set,2,1,h+j,0,rules+j,0};
        CHECK(c5mlAttachV2(&all[j]->bindings,&all[j]->life,&set,names[j]) && c5mlPublish(&all[j]->life));
    }
    saved3=table[1];order=0;
    CHECK(TRY(1)==21 && order==12345 && seenResult==21 && seenStatus==C5ML_FORWARDED);
    order=0;CHECK(TRY(42)==900 && order==1235 && seenResult==900 && seenStatus==C5ML_CONSUMED);
    order=0;CHECK(TRY(43)==800 && order==12345 && seenResult==800 && postCount==3);
    // A nested game call gets its own batch. If a DLL is removed and
    // reloaded during the outer original, its new listener must not see it.
    C5MLBatch outer;
    C5MLCall call={&host,0,{1,(U)buf,16},0};
    C5MLRoute *route=e.bindings.links[0].route;
    order=0;CHECK(!c5mlBefore(route,&call,&outer) && order==1234);
    order=0;CHECK(TRY(2)==22 && order==12345 && postCount==4);
    unbindShared(&e);
    C5MLHooksV2 late={sizeof late,2,1,h+4,0,rules+4,0};
    CHECK(c5mlAttachV2(&e.bindings,&e.life,&late,"Post") && c5mlPublish(&e.life));
    c5mlAfter(route,&call,&outer,0);
    CHECK(postCount==4);
    unbindShared(&a);
    rules[0].priority=9;
    C5MLHooksV2 higher={sizeof higher,2,1,h,0,rules,0};
    CHECK(c5mlAttachV2(&a.bindings,&a.life,&higher,"B") && c5mlPublish(&a.life));
    order=0;CHECK(TRY(1)==21 && order==21345);
    unbindShared(&a);
    C5MLHook combo[]={one,h[0],h[0]};
    combo[0].handle=readFirst;
    combo[2].entry=(void**)&table[2];combo[2].shape=C5ML_AFTER_INT0;
    combo[2].original=original0;combo[2].handle=after;
    C5MLRule plan[]={{1,0,0,0},{3,0,0,0},{4,0,0,0}};
    C5MLHooksV2 choice={sizeof choice,2,3,combo,0,plan,granted};
    // A bad descriptor cannot be fixed by turning off an unrelated mod.
    combo[1].shape=C5ML_VOID_WORD;
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&choice,"Test") && !a.bindings.conflict);
    combo[1].shape=three.shape;
    combo[1].original=original1;
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&choice,"Test") && !a.bindings.conflict);
    combo[1].original=three.original;
    C5MLHook duplicate[]={combo[0],combo[0]};
    C5MLRule duplicateRules[]={{3,0,0,0},{3,0,0,1}};
    C5MLHooksV2 self={sizeof self,2,2,duplicate,0,duplicateRules,granted};
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&self,"Test") && !a.bindings.conflict && !a.bindings.count);
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&choice,"Test") && a.bindings.conflict==names[3]);
    CHECK(a.bindings.blocked[0]==names[3]);
    CHECK(!a.bindings.count && table[0]==original1 && table[1]==saved3);
    plan[1]=(C5MLRule){2,10,4,0};
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&choice,"Test") && a.bindings.conflict==names[2]);
    plan[1].writes=8;
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&choice,"Test") && !a.bindings.count);
    plan[1].writes=4;
    plan[0].group=plan[1].group=2;
    CHECK(c5mlAttachV2(&a.bindings,&a.life,&choice,"Test") && mask==1 && a.bindings.count==1);
    CHECK(!a.bindings.blocked[0] && a.bindings.blocked[2]==names[2]);
    CHECK(table[0]==original1 && table[1]==saved3 && c5mlPublish(&a.life));
    C5MLInt0 read=table[2];step=0;
    CHECK(read(&step)==1 && seenResult==1 && seenStatus==C5ML_FORWARDED);
    unbindShared(&a);
    plan[2].phase=C5ML_FILTER;
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&choice,"Test"));
    C5MLRule rule={C5ML_COOPERATIVE,0,1,0};
    C5MLHook co=three;
    co.handle=cooperate;
    C5MLHooksV2 control={sizeof control,2,1,&co,0,&rule,0};
    CHECK(!c5mlAttachV2(&a.bindings,&a.life,&control,"Pause"));
    rule.writes=0;
    CHECK(c5mlAttachV2(&a.bindings,&a.life,&control,"Pause") && c5mlPublish(&a.life));
    d.bindings.links[0].canYield=allow;
    CHECK(TRY(1)==21 && cooperativeCalls==1 && seenStatus==C5ML_FORWARDED);
    yieldOK=1;
    CHECK(TRY(1)==750 && cooperativeCalls==2 && seenStatus==C5ML_CONSUMED);
    CHECK(TRY(42)==900 && cooperativeCalls==2);
    unbindShared(&a);
    for(U j=1;j<5;j++)unbindShared(all[j]);
    CHECK(table[1]==original3 && table[2]==original0);
}
