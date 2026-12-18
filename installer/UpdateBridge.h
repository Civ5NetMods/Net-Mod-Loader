// A target is registered only from a signed catalog record. Lua passes a
// numeric handle, never a path, URL, command line or installation directory.
typedef struct {char id[32],version[16]; U installed,state;} Target;
enum {HEADER=8192, STRIDE=4160, MAX_TARGETS=129};
static Target targets[MAX_TARGETS];
static U targetCount,active;
static U registerModule(U installed){
    U i,j;
    for(i=1;i<=targetCount;i++){
        for(j=0;j<32&&targets[i].id[j]==(char)manifest[20+j];j++){}
        if(j==32&&targets[i].installed==installed)return i;
    }
    if(targetCount+1>=MAX_TARGETS)return 0;
    i=++targetCount;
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
static B *view;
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
        U size=HEADER+(op<=2?(targetCount+1)*STRIDE:0);
        mapping=CreateFileMappingW(BAD,0,4,0,size,name);
        ok=mapping&&GetLastError()!=183;
        if(ok){view=MapViewOfFile(mapping,6,0,0,size);ok=view!=0;}
    }
    if(ok){
        if(op<=2){
            view[4140]=(B)(targetCount+1);
            for(U t=0;t<=targetCount;t++){
                B *row=view+HEADER+t*STRIDE;
                for(i=0;i<32;i++)row[4100+i]=(B)targets[t].id[i];
                for(i=0;i<4;i++)row[4132+i]=(B)(targets[t].installed>>(8*i));
            }
        }
        for(i=0;i<16;i++)view[4+i]=(B)targets[active].version[i];
        for(i=0;i<32;i++)view[4100+i]=(B)targets[active].id[i];
        for(i=0;i<4;i++)view[4132+i]=(B)(targets[active].installed>>(8*i));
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
static void pushBatch(VM *L){
    lua_createtable(L,0,3);
    integer(L,"state",result);integer(L,"target",0);
    lua_pushstring(L,"items");lua_createtable(L,targetCount,1);
    for(U t=0;t<=targetCount;t++){
        U offset=HEADER+t*STRIDE;
        U state=result==1?num(view+offset+4096):result;
        if(!state||state==4||state>9)state=5;
        targets[t].state=state;
        lua_createtable(L,0,4);
        integer(L,"state",state);
        if(state==1||state==2||state==3){
            copyField(targets[t].version,16,offset+4);
            copyField(enNotes,sizeof enNotes,offset+32);
            copyField(ruNotes,sizeof ruNotes,offset+2048);
            str(L,"version",targets[t].version);str(L,"notes",enNotes);str(L,"notesRu",ruNotes);
        }
        lua_rawseti(L,-2,(int)t);
    }
    lua_rawset(L,-3);
}
// 0 poll, 1 cached check, 2 refresh, 3 download, 4 update, 5 remove module, 6 remove loader.
static int update(VM *L){
    U op=(U)lua_tointeger(L,1),t=(U)lua_tointeger(L,2),code=5;
    if(t>targetCount||op>6||((op==1||op==2)&&t)||(op==5&&!t)||(op==6&&t))return 0;
    if(process&&(!GetExitCodeProcess(process,&code)||code!=259)){
        result=code>=1&&code<=9?code:5;
        if(operation==1||operation==2){
            pushBatch(L);
            CloseHandle(process);process=0;releaseMap();operation=0;
            return 1;
        }
        targets[active].state=result;
        if(result<=4){
            copyField(targets[active].version,16,4);
            copyField(enNotes,sizeof enNotes,32);
            copyField(ruNotes,sizeof ruNotes,2048);
        }
        CloseHandle(process);process=0;releaseMap();operation=0;
    }
    U prior=targets[t].state;
    if(!process&&op&&result!=4){
        active=t;
        if(!(op==1||op==2||op==5||op==6||(op==3&&prior==2)||(op==4&&prior==3))||!launch(op)){
            result=5;targets[t].state=5;
        }
    }
    U state=process?(view&&num(view+4096)==1?4:0):result;
    lua_createtable(L,0,7);
    integer(L,"state",state);integer(L,"op",operation);integer(L,"target",active);
    integer(L,"progress",view?num(view):0);
    str(L,"version",targets[active].version);str(L,"notes",enNotes);str(L,"notesRu",ruNotes);
    return 1;
}
