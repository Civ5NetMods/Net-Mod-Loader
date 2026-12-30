// Installed targets come from signed records. Offers come from the verified release feed. Lua passes a
// numeric handle, never a path, URL, command line or installation directory.
typedef struct {char id[32],version[16]; U installed,state,present,pending,subscribe; char chosen[16],digest[64]; B needIcon;} Target;
enum {HEADER=8192, STRIDE=4176, MAX_TARGETS=129};
static Target targets[MAX_TARGETS*2-1];
enum {SLOTS=MAX_TARGETS*2-1, JOB_SIZE=120};
static U targetCount,active,batchTargets[MAX_TARGETS];
static B catalogDigest[64];
API U __stdcall WaitForSingleObject(Handle,U);
API U __stdcall GetProcessId(Handle);
API Handle __stdcall CreateMutexW(Handle,int,const W*);
SYS ReleaseMutex(Handle);
// A newly launched copy must not read a half-written MODS directory.
static int collectWhenIdle(VM *L,Crypto *c,U *rejected,int listing){
    Handle gate=CreateMutexW(0,0,L"Local\\NetModLoader.Setup.1");
    if(!gate)return 0;
    U state=WaitForSingleObject(gate,15000);
    int ok=0;
    if(state==0||state==128){
        ok=collect(L,c,rejected,listing);
        ReleaseMutex(gate);
    }
    CloseHandle(gate);
    return ok;
}

static int installedProduct(const char *id){
    for(U t=1;t<=targetCount;t++)if(targets[t].installed){
        U i=0;
        while(i<32 && targets[t].id[i]==id[i]){
            if(!id[i])return 1;
            i++;
        }
    }
    return 0;
}
static void requestCatalogIcon(U t,int missing){targets[t].needIcon=(B)missing;}
static U registerModule(U installed){
    U i,j;
    for(i=1;i<=targetCount;i++){
        for(j=0;j<32&&targets[i].id[j]==(char)manifest[20+j];j++){}
        if(j==32&&targets[i].installed==installed)return i;
    }
    for(i=1;i<=targetCount&&targets[i].installed;i++){}
    if(i>=MAX_TARGETS)return 0;
    if(i>targetCount)targetCount=i;
    targets[i].state=0;
    targets[i].needIcon=0;
    for(j=0;j<32;j++)targets[i].id[j]=(char)manifest[20+j];
    targets[i].installed=installed;
    return i;
}
API int lua_tointeger(VM*,int);
API void lua_pushcclosure(VM*,int (*)(VM*),int);
API U __stdcall GetCurrentProcessId(void);
API U __stdcall GetModuleFileNameW(Handle,W*,U);
API Handle __stdcall CreateFileMappingW(Handle,Handle,U,U,U,const W*);
API void *__stdcall MapViewOfFile(Handle,U,U,U,U);
SYS UnmapViewOfFile(void*);
SYS CreateProcessW(const W*,W*,Handle,Handle,int,U,Handle,const W*,void*,void*);
SYS GetExitCodeProcess(Handle,U*);
extern B __ImageBase;
static Handle process,mapping;
static Handle iconProcess,iconMap;
static B *iconRequest;
static int iconRepeat;
static B *view,*exitView;
static Handle exitMap;
static void storeNumber(B *dst,U n){
    for(U i=0;i<4;i++)dst[i]=(B)(n>>(8*i));
}
static U writeQueue(B *dst){
    U count=0;
    for(U t=0;t<SLOTS;t++){
        Target *a=targets+t;
        if(!a->pending)continue;
        if(dst){
            B *r=dst+32+count*JOB_SIZE;
            storeNumber(r,a->pending==4 && a->subscribe?14:a->pending);storeNumber(r+4,a->installed);
            for(U i=0;i<32;i++)r[8+i]=(B)a->id[i];
            for(U i=0;i<16;i++)r[40+i]=(B)a->chosen[i];
            for(U i=0;i<64;i++)r[56+i]=(B)a->digest[i];
        }
        count++;
    }
    if(dst)storeNumber(dst,count);
    return count;
}
static W worker[LIMIT],cwd[LIMIT],cmd[LIMIT];
static char enNotes[2016],ruNotes[2048];
static U result,operation;
static U decimal(W *s,U n){
    U i=0;
    if(n>=10)i=decimal(s,n/10);
    s[i++]=(W)('0'+n%10);s[i]=0;return i;
}
static void releaseMap(void){
    if(view)UnmapViewOfFile(view);
    if(mapping)CloseHandle(mapping);
    view=0;mapping=0;
}
static int launch(U op){
    // Local inventory changes reuse the session's verified catalog.
    int rescan=op==16;
    if(rescan){
        if(!catalogDigest[0])return 0;
        op=1;
    }
    W id[12],name[LIMIT/2];U i=0;
    decimal(id,GetCurrentProcessId());
    const W *prefix=op==8?L"Local\\C5ML.Queue.":op==7?L"Local\\C5ML.Icons.":L"Local\\C5ML.Update.";
    for(;prefix[i];i++)name[i]=prefix[i];
    for(U j=0;id[j];j++)name[i++]=id[j];
    name[i]=0;
    U n=GetModuleFileNameW(&__ImageBase,cwd,LIMIT);
    if(!n||n>=LIMIT)return 0;
    while(n&&cwd[n-1]!='\\')n--;
    if(!n)return 0;
    cwd[n]=0;
    if(!concat(worker,cwd,L"C5MLUpdate.exe",L""))return 0;
    Handle f=file(worker);if(f==BAD)return 0;
    Handle provider=0;
    int ok=BCryptOpenAlgorithmProvider(&provider,shaName,0,0)>=0;
    if(ok){
        Crypto c={provider,0};
        ok=verifyOpen(&c,f,workerHash);
        BCryptCloseAlgorithmProvider(provider,0);
    }
    if(ok){
        U size=op==8?32+SLOTS*JOB_SIZE:HEADER+(op<=2?(targetCount+MAX_TARGETS)*STRIDE:0);
        mapping=CreateFileMappingW(BAD,0,4,0,size,name);
        ok=mapping&&GetLastError()!=183;
        if(ok){view=MapViewOfFile(mapping,6,0,0,size);ok=view!=0;}
    }
    if(ok){
        if(op==8)writeQueue(view);
        else if(op==7){
            U count=num(iconRequest+4232);
            storeNumber(view+4140,count);
            for(i=0;i<count*32;i++)view[i]=iconRequest[i];
            for(i=0;i<64;i++)view[4152+i]=catalogDigest[i];
        }
        else if(op<=2){
            // Keep Lua handles stable. Omit retired revisions from release checks.
            U count=0;
            for(U t=0;t<=targetCount;t++){
                if(t&&!targets[t].installed)continue;
                batchTargets[count]=t;
                B *row=view+HEADER+count++*STRIDE;
                for(i=0;i<32;i++)row[4100+i]=(B)targets[t].id[i];
                for(i=0;i<4;i++)row[4132+i]=(B)(targets[t].installed>>(8*i));
                row[4173]=targets[t].needIcon;
            }
            view[4140]=(B)count;
            if(rescan){
                view[4228]=1;
                for(i=0;i<64;i++)view[4152+i]=catalogDigest[i];
            }
        }
        if(op>=3&&op<=6){
            Target *a=targets+active;
            for(i=0;i<16;i++)view[4+i]=(B)a->chosen[i];
            for(i=0;i<32;i++)view[4100+i]=(B)a->id[i];
            storeNumber(view+4132,a->installed);
            view[4220]=(B)(op==4 && a->subscribe);
            for(i=0;i<64;i++)view[4152+i]=(B)a->digest[i];
        }
        concat(cmd,L"C5MLUpdate.exe ",id,L" ");
        i=0;while(cmd[i])i++;
        cmd[i++]=(W)('0'+op);cmd[i]=0;
        U si[17],pi[4];for(i=0;i<17;i++)si[i]=0;si[0]=sizeof si;
        ok=CreateProcessW(worker,cmd,0,0,0,0,0,cwd,si,pi);
        if(ok){process=(Handle)pi[0];CloseHandle((Handle)pi[1]);operation=op;}
    }
    CloseHandle(f);
    if(!ok)releaseMap();
    return ok;
}
// The icon worker has no access to the install queue and never occupies its slot.
static void startIcons(void){
    U count=num(view+4232);
    if(!count || count>=MAX_TARGETS)return;
    if(iconProcess){iconRepeat=1;return;}
    Handle oldProcess=process,oldMap=mapping;
    U oldOp=operation;
    iconRequest=view;
    process=mapping=0;view=0;
    if(launch(7)){
        iconProcess=process;iconMap=mapping;
        UnmapViewOfFile(view);
    }
    process=oldProcess;mapping=oldMap;operation=oldOp;
    view=iconRequest;iconRequest=0;
}
static int pollIcons(void){
    U code=5;
    if(!iconProcess)return 2;
    if(GetExitCodeProcess(iconProcess,&code) && code==259)return 0;
    CloseHandle(iconProcess);CloseHandle(iconMap);
    iconProcess=iconMap=0;
    int refresh=code==1 || iconRepeat;
    iconRepeat=0;
    return refresh?1:2;
}
// The exit handoff uses a separate mapping even during a download.
// Commit only once the worker has opened the game process and read the complete queue.
static int confirmExit(U russian){
    if(exitMap||!writeQueue(0))return 1;
    Handle oldProcess=process,oldMap=mapping;
    B *oldView=view;U oldOp=operation;
    process=mapping=0;view=0;
    int ok=launch(8);
    if(ok){
        volatile B *ack=view+4;
        for(U i=0;i<500&&!*ack;i++){
            if(WaitForSingleObject(process,20)==0)break;
        }
        ok=*ack==1;
        CloseHandle(process);
        if(ok){
            exitMap=mapping;exitView=view;
            if(oldView&&oldProcess){
                oldView[4148]=1;
                storeNumber(exitView+16,GetProcessId(oldProcess));
            }
            exitView[12]=(B)russian;
            exitView[8]=1;
        }else releaseMap();
    }
    process=oldProcess;mapping=oldMap;view=oldView;operation=oldOp;
    return ok;
}
static void copyField(char *target,U size,U offset){
    for(U i=0;i<size-1;i++)target[i]=(char)view[offset+i];
    target[size-1]=0;
}
static void pushBatch(VM *L){
    lua_createtable(L,0,3);
    integer(L,"state",result);integer(L,"target",0);
    // Keep the previous handles and pinned digest usable after a failed refresh.
    if(result!=1)return;
    integer(L,"cached",num(view+4224));
    U offerCount=num(view+4144);
    refreshPublications();
    for(U i=0;i<64;i++)catalogDigest[i]=view[4152+i];
    startIcons();
    if(iconProcess)integer(L,"icons",1);
    lua_pushstring(L,"items");lua_createtable(L,targetCount,1);
    for(U t=MAX_TARGETS;t<SLOTS;t++)targets[t].present=0;
    if(offerCount>=MAX_TARGETS)offerCount=0;
    // A local rescan may have registered more targets since this worker started.
    U count=num(view+4140);
    if(!count||count>targetCount+1)count=0;
    for(U row=0;row<count+offerCount;row++){
        U offset=HEADER+row*STRIDE;
        // Keep registered handles stable even when the offer list changes.
        U t=row<count?batchTargets[row]:0;
        if(row>=count){
            U freeSlot=SLOTS;
            for(t=MAX_TARGETS;t<SLOTS;t++){
                if(targets[t].present)continue;
                if(!targets[t].pending){if(freeSlot==SLOTS)freeSlot=t;continue;}
                U i=0;
                while(i<32&&(B)targets[t].id[i]==view[offset+4100+i])i++;
                if(i==32)break;
            }
            if(t==SLOTS)t=freeSlot;
            if(t==SLOTS)continue;
            targets[t].present=1;
        }
        U state=num(view+offset+4096);
        if(!state||state==4||state>9)state=5;
        targets[t].state=state;
        lua_createtable(L,0,4);
        integer(L,"state",state);
        if(t>=MAX_TARGETS){
            copyField(targets[t].id,32,offset+4100);
            str(L,"id",targets[t].id);
        }
        if(t && view[offset+4140] && (t>=MAX_TARGETS || targets[t].needIcon)){
            Crypto c={0,0};
            if(BCryptOpenAlgorithmProvider(&c.hash,shaName,0,0)>=0){
                if(iconCache(&c,view+offset+4141,1))displayIconPath(L);
                BCryptCloseAlgorithmProvider(c.hash,0);
            }
        }
        if(t)integer(L,"workshop",managedProduct(targets[t].id));
        if(state==1||state==2||state==3){
            copyField(targets[t].version,16,offset+4);
            copyField(enNotes,sizeof enNotes,offset+32);
            copyField(ruNotes,sizeof ruNotes,offset+2048);
            str(L,"version",num(view+offset+4136)?"":targets[t].version);str(L,"notes",enNotes);str(L,"notesRu",ruNotes);
        }
        lua_rawseti(L,-2,(int)t);
    }
    lua_rawset(L,-3);
}
// 4 enqueue a signed release, 5/6 remove module/loader, 7 undo, 8 confirm exit, 9 revoke.
static int schedule(U op,U t){

    if(op==9){
        if(exitMap){
            exitView[8]=2;UnmapViewOfFile(exitView);CloseHandle(exitMap);exitMap=0;exitView=0;
        }
        return 1;
    }
    if(exitMap||op>7)return 0;
    Target *a=targets+t;
    if(op==7){
        if(operation==3&&active==t&&view)view[4148]=1;
        a->pending=a->subscribe=0;
        return 1;
    }
    if(a->pending)return 0;
    if(op==4){
        if(targets[0].pending==6||(a->state!=2&&a->state!=3))return 0;
        for(U i=0;i<16;i++)a->chosen[i]=a->version[i];
        for(U i=0;i<64;i++)a->digest[i]=(char)catalogDigest[i];
    }else if(op==5){
        if(!t||t>=MAX_TARGETS)return 0;
    }else{
        if(t)return 0;
        for(U i=0;i<SLOTS;i++)if(targets[i].pending==4)return 0;
    }
    a->subscribe=0;
    a->pending=op;
    return 1;
}
// A successful live removal changes only the local inventory. Reuse the
// verified catalog snapshot and never overwrite a queued download's handle.
static U restoreOffer(U retired){
    Target *old=targets+retired;
    if(!catalogDigest[0]||installedProduct(old->id))return 0;
    U slot=0;
    for(U t=MAX_TARGETS;t<SLOTS;t++){
        Target *a=targets+t;
        if(!a->present&&!a->pending){
            if(!slot)slot=t;
            continue;
        }
        U i=0;
        while(i<32&&a->id[i]==old->id[i])i++;
        // A newly installed module can still have its original offer.
        if(i==32)return !a->pending&&a->present&&(a->state==2||a->state==3)?t:0;
    }
    if(!slot||old->state<1||old->state>3||!old->version[0])return 0;
    Target *a=targets+slot;
    for(U i=0;i<32;i++)a->id[i]=old->id[i];
    for(U i=0;i<16;i++)a->version[i]=old->version[i];
    a->state=2;
    a->present=1;
    return slot;
}
// 0 poll, 1 cached check, 2 refresh, 3 download a queued package.
static int update(VM *L){
    U op=(U)lua_tointeger(L,1),t=(U)lua_tointeger(L,2),code=5,workshop=0,offer=0;
    if(op==11&&!t)return scanCatalog(L,1);
    if(op==17&&!t){lua_pushinteger(L,pollIcons());return 1;}
#ifdef CML_MANAGED
    if(op==15)return controller(L,t);
#endif
    if(t>=SLOTS)return 0;
    // The pinned offer may have disappeared from the latest feed while queued.
    if(t>targetCount&&!(op==0&&process&&active==t)&&
       (t<MAX_TARGETS||(!targets[t].present&&!targets[t].pending)))return 0;
    if(t&&t<MAX_TARGETS&&!targets[t].installed&&op!=0)return 0;
    // 12/13 transfer a prepared update/removal from the exit queue to a live worker.
    if(op==12||op==13){
        Target *a=targets+t;
        if(!t||t>=MAX_TARGETS||process||exitMap||a->pending!=(op==12?4u:5u)||
           (op==12&&a->state!=3))return 0;
        active=t;
        if(!launch(op==12?5:6))return 0;
        a->pending=0;
        lua_pushinteger(L,1);return 1;
    }
    if(op==8){lua_pushinteger(L,!t&&confirmExit(lua_tointeger(L,3)==1));return 1;}
    // Transfer a verified first install out of the exit queue before publishing it.
    if(op==10){
        if(t<MAX_TARGETS||targets[t].pending!=4||targets[t].installed||process||exitMap)return 0;
        active=t;
        if(!launch(4))return 0;
        targets[t].pending=0;
        lua_pushinteger(L,1);return 1;
    }
    // Install-and-subscribe button action. No publication ID from Lua.
    if(op==14){
        int queued=t>=MAX_TARGETS && !targets[t].installed && managedProduct(targets[t].id) && schedule(4,t);
        if(queued)targets[t].subscribe=1;
        lua_pushinteger(L,queued);return 1;
    }
    if(op>=4&&op!=16){lua_pushinteger(L,schedule(op,t));return 1;}
    if((op==1||op==2||op==16)&&t)return 0;
    if(process&&(!GetExitCodeProcess(process,&code)||code!=259)){
        result=code>=1&&code<=9?code:5;
        int batch=operation<=2;
        if(batch)pushBatch(L);
        else if(result==4&&operation==4)workshop=num(view+4216);
        else if(result==4&&(operation==5||operation==6)){
            if(operation==6)workshop=num(view+4216);
#ifdef CML_MANAGED
            retireInstance(active);
#endif
            targets[active].installed=0;
            if(operation==6)offer=restoreOffer(active);
            targets[active].state=0;
        }
        else if(result==3&&targets[active].pending==4)targets[active].state=3;
        CloseHandle(process);process=0;releaseMap();operation=0;
        if(batch)return 1;
    }
    if(!process&&op){
        active=t;
        if((op==3&&targets[t].pending!=4)||!launch(op))result=5;
    }
    lua_createtable(L,0,4);
    integer(L,"state",process?0:result);integer(L,"op",operation);integer(L,"target",active);
    integer(L,"progress",view?num(view):0);
    if(offer){
        integer(L,"offer",offer);
        str(L,"version",targets[offer].version);
        integer(L,"listed",managedProduct(targets[offer].id));
    }
    if(workshop)integer(L,"workshop",workshop);
    return 1;
}
