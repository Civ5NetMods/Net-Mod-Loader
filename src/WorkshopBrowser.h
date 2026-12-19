// Adapter for the Workshop comparison in stock Civ V 1.0.3.279.
// Only the local Civ V database read in the mod browser uses the view.
// The SQL connection, Steam client and published files are owned by Civ V.
#include "WorkshopView.h"

typedef B (__thiscall *CivQuery)(void *,void *,const char *,int);
typedef struct {void *base,*allocation; U initial,size,state,protect,type;} CivPage;
API Handle __stdcall GetModuleHandleW(const W *);
API int __stdcall GetModuleHandleExW(U,const void *,Handle *);
API void *__stdcall GetProcAddress(Handle,const char *);
API U __stdcall VirtualQuery(const void *,CivPage *,U);
SYS VirtualProtect(void *,U,U,U *);
typedef struct { B digest[32]; U query,select,caller; } BrowserBuild;
static const BrowserBuild browserBuilds[]={
    // DX9
    {{0x2B,0x94,0x44,0xC8,0x84,0x77,0x71,0x7A,0x19,0xB3,0xCE,0x91,0xDB,0x67,0x98,0x69,0xEB,0xB5,0x2D,0x15,0x29,0xF0,0x0A,0x68,0x49,0x17,0x9B,0x3E,0xA9,0x0D,0x8B,0xE0},0x52c05c,0x602534,0x14bad},
    // DX11
    {{0xA7,0xB4,0xF5,0x20,0x48,0xBB,0x58,0x90,0xB1,0xF3,0x16,0x85,0x2F,0x1C,0x0E,0x12,0xBB,0xD6,0xE5,0xE9,0x68,0x5D,0x20,0xB1,0x67,0xFB,0xD3,0x52,0x19,0x6B,0xD5,0x86},0x539070,0x617074,0x14ddf},
    // Tablet
    {{0x67,0xE1,0x46,0x81,0xD1,0xEC,0x8C,0x2A,0xCA,0x49,0xF0,0xF4,0x8B,0x54,0xF8,0xD3,0xED,0x49,0xE0,0xFF,0x74,0x17,0xA0,0x80,0x92,0xF0,0xEE,0xD1,0x26,0xC6,0x48,0xA7},0x53b070,0x6191e4,0x14e0f},
};
static struct {
    CivQuery execute;
    const char *select;
    const void *caller;
    U state,views,subscribed,failed,lastError;
} browser;

// In the stock Workshop job the vector of RemoteStorage detail records,
// query result and connection are locals with the same layout in all three
// builds. Inspect only the snapshot already fetched by that particular job.
typedef struct {
    const WorkshopDetail *first,*last,*limit;
    B gap[0x170-0x48-12];
    B result[0x230-0x170];
} WorkshopRead;
static int readableDetails(const WorkshopDetail *p,U bytes){
    if(!bytes)return 1;
    CivPage region;
    if(!p || ((U)p&3) || VirtualQuery(p,&region,sizeof region)!=sizeof region ||
       region.state!=0x1000 || region.protect!=4)return 0;
    U delta=(U)p-(U)region.base;
    return delta<=region.size && bytes<=region.size-delta;
}
static int jobView(void *connection,void *result,char *out){
    if((U)connection-(U)result!=sizeof(((WorkshopRead*)0)->result))return -1;
    const WorkshopRead *job=(const WorkshopRead*)((const B*)result-__builtin_offsetof(WorkshopRead,result));
    U bytes=(U)job->last-(U)job->first;
    int count=workshopCount(bytes);
    if((U)job->last>(U)job->limit || count<0)return -2;
    if(!readableDetails(job->first,bytes))return -3;
    AcquireSRWLockExclusive(&publicationsLock);
    int seen=workshopView(job->first,(U)count,publications.ids,publicationCount,out);
    ReleaseSRWLockExclusive(&publicationsLock);
    return seen<0?-4:seen;
}
static B __thiscall browserQuery(void *db,void *result,const char *sql,int length){
    if(sql==browser.select && __builtin_return_address(0)==browser.caller && length==-1){
        char *view=HeapAlloc(GetProcessHeap(),0,WORKSHOP_QUERY_SIZE);
        int subscribed=view?jobView(db,result,view):-5;
        B ok=subscribed>=0 && browser.execute(db,result,view,-1);
        if(view)HeapFree(GetProcessHeap(),0,view);
        if(ok){
            __atomic_fetch_add(&browser.views,1,__ATOMIC_RELAXED);
            if(subscribed)__atomic_fetch_add(&browser.subscribed,(U)subscribed,__ATOMIC_RELAXED);
            return ok;
        }
        __atomic_store_n(&browser.lastError,subscribed<0?(U)-subscribed:5u,__ATOMIC_RELAXED);
        __atomic_fetch_add(&browser.failed,1,__ATOMIC_RELAXED);
    }
    return browser.execute(db,result,sql,length);
}

static const BrowserBuild *browserBuild(Crypto *c){
    W exe[LIMIT];
    U n=GetModuleFileNameW(0,exe,LIMIT);
    if(!n || n>=LIMIT)return 0;
    // The test runner and other Lua hosts must never install the adapter.
    const W *name=exe+n;
    while(name!=exe && name[-1]!='\\')--name;
    static const W prefix[]=L"CivilizationV";
    for(U i=0;prefix[i];i++)if((name[i]|32)!=(prefix[i]|32))return 0;
    for(U i=0;i<sizeof browserBuilds/sizeof *browserBuilds;i++){
        Handle f=file(exe);
        if(f==BAD)return 0;
        int ok=verifyOpen(c,f,browserBuilds[i].digest);
        CloseHandle(f);
        if(ok)return browserBuilds+i;
    }
    return 0;
}

static U connectBrowser(Crypto *c){
    const BrowserBuild *build=browserBuild(c);
    B *game=GetModuleHandleW(0);
    if(!build || !game)return 0;
    const char *query=(const char*)(game+build->select);
    for(U i=0;i<sizeof workshopSelect;i++)if(query[i]!=workshopSelect[i])return 0;
    Handle database=GetModuleHandleW(L"CvGameDatabaseWin32Final Release.dll");
    if(!database)return 0;
    CivQuery original=(CivQuery)GetProcAddress(database,"?Execute@Connection@Database@@QBE_NAAVResults@2@PBDH@Z");
    CivQuery *entry=(CivQuery*)(game+build->query);
    CivPage page;
    if(!original || VirtualQuery(entry,&page,sizeof page)!=sizeof page || page.allocation!=game ||
       page.type!=0x1000000 || page.protect!=2 || __atomic_load_n(entry,__ATOMIC_ACQUIRE)!=original)return 0;
    // A data reference in the running browser can outlive a Lua VM.
    Handle lifetime;
    if(!GetModuleHandleExW(5,&browser,&lifetime))return 0;
    browser.execute=original;
    browser.select=query;
    browser.caller=game+build->caller;
    U old,discard;
    if(!VirtualProtect(entry,sizeof *entry,4,&old))return 0;
    int linked=old==2 && __atomic_compare_exchange_n(entry,&original,browserQuery,0,__ATOMIC_ACQ_REL,__ATOMIC_ACQUIRE);
    if(!VirtualProtect(entry,sizeof *entry,old,&discard))return 4;
    return linked?2:3;
}
static void browserStatus(VM *L,Crypto *c,int init){
    U expected=0;
    if(init && c->hash && __atomic_compare_exchange_n(&browser.state,&expected,1,0,__ATOMIC_ACQ_REL,__ATOMIC_ACQUIRE))
    {
        refreshPublications();
        U state=connectBrowser(c);
        __atomic_store_n(&browser.state,state?state:3,__ATOMIC_RELEASE);
    }
    integer(L,"workshopFilter",__atomic_load_n(&browser.state,__ATOMIC_ACQUIRE));
    integer(L,"workshopManaged",publicationCount);
    integer(L,"workshopReads",__atomic_load_n(&browser.views,__ATOMIC_RELAXED));
    integer(L,"workshopPresent",__atomic_load_n(&browser.subscribed,__ATOMIC_RELAXED));
    integer(L,"workshopErrors",__atomic_load_n(&browser.failed,__ATOMIC_RELAXED));
    U error=__atomic_load_n(&browser.lastError,__ATOMIC_RELAXED);
    if(error)str(L,"workshopIssue",error==1?"layout":error==2?"size":error==3?"read":error==4?"metadata":"query");
}
