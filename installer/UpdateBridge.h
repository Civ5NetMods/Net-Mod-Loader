// Compiled into the catalogue for setup builds. Lua can only select a fixed
// operation. The executable, its hash and the release source are build inputs.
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
static B *view;
static W worker[LIMIT],cwd[LIMIT],cmd[LIMIT];
static char release[16],enNotes[2016],ruNotes[2048];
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
    W id[12],name[LIMIT/2];U i=0;
    decimal(id,GetCurrentProcessId());
    const W *prefix=L"Local\\C5ML.Update.";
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
        mapping=CreateFileMappingW(BAD,0,4,0,4096,name);
        ok=mapping&&GetLastError()!=183;
        if(ok){view=MapViewOfFile(mapping,6,0,0,4096);ok=view!=0;}
    }
    if(ok){
        for(i=0;i<16;i++)view[4+i]=(B)release[i];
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
static void copyField(char *target,U size,U offset){
    for(U i=0;i<size-1;i++)target[i]=(char)view[offset+i];
    target[size-1]=0;
}
// 0 polls, 1 uses the daily cache, 2 refreshes, 3 downloads, 4 hands off.
static int update(VM *L){
    U op=(U)lua_tointeger(L,1),code=5;
    if(process&&(!GetExitCodeProcess(process,&code)||code!=259)){
        result=code>=1&&code<=7?code:5;
        if(result<=4){
            copyField(release,sizeof release,4);
            copyField(enNotes,sizeof enNotes,32);
            copyField(ruNotes,sizeof ruNotes,2048);
        }
        CloseHandle(process);process=0;releaseMap();operation=0;
    }
    if(!process&&op&&op<=4&&result!=4&&
        ((op==1&&!result)||op==2||(op==3&&result==2)||(op==4&&result==3))){
        if(!launch(op))result=5;
    }
    lua_createtable(L,0,6);
    integer(L,"state",process?0:result);integer(L,"op",operation);
    integer(L,"progress",view?num(view):0);
    str(L,"version",release);str(L,"notes",enNotes);str(L,"notesRu",ruNotes);
    return 1;
}
