// Measure the same indirect call with no installed bridge, one legacy handler,
// one subscriber, then five different phases. Host.c provides real read-only
// slots, page checks and loader-owned subscriptions.
WIN int __stdcall QueryPerformanceCounter(unsigned long long *);
WIN void *__stdcall GetStdHandle(U);
WIN int __stdcall WriteFile(void*,const void*,U,U*,void*);
static int noop(C5MLCall *f){ (void)f;return 0; }
static int available(C5MLHandler h){return h==noop;}
static void sample(void){
    unsigned long long start,end;
    C5MLVoid1 volatile fn=table[0];
    for(U i=0;i<10000;i++)fn(buf,i);
    CHECK(QueryPerformanceCounter(&start));
    for(U i=0;i<1000000;i++)fn(buf,i);
    CHECK(QueryPerformanceCounter(&end) && fallback==999999);
    U delta=(U)(end-start),written;
    char line[12];line[10]='\r';line[11]='\n';
    for(int i=9;i>=0;i--){line[i]=(char)('0'+delta%10);delta/=10;}
    CHECK(WriteFile(GetStdHandle((U)-11),line,sizeof line,&written,0) && written==sizeof line);
}
static void timing(void){
    Module *modules[]={&a,&b,&c,&d,&e};
    C5MLRule rules[]={{1,0,0,0},{2,0,0,0},{5,0,0,0},{3,0,0,0},{4,0,0,0}};
    one.handle=noop;
    C5MLHooks legacy={sizeof legacy,C5ML_HOOK_ABI,1,&one,0};
    for(U run=0;run<5;run++){
        sample();
        CHECK(c5mlAttach(&a.bindings,&a.life,&legacy) && c5mlPublish(&a.life));
        sample();
        unbindShared(&a);
        for(U j=0;j<5;j++){
            Module *m=modules[j];
            C5MLHooksV2 item={sizeof item,C5ML_SHARED_ABI,1,&one,0,rules+j,0};
            CHECK(c5mlAttachV2(&m->bindings,&m->life,&item,"Timing"));
            m->bindings.links[0].canYield=available;
            CHECK(c5mlPublish(&m->life));
            if(!j || j==4)sample();
        }
        for(U j=0;j<5;j++)unbindShared(modules[j]);
    }
}
