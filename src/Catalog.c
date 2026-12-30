// Scanning only validates metadata. Managed DLLs open on explicit activation.
typedef unsigned int U;
typedef unsigned char B;
typedef unsigned short W;
typedef void *Handle;
typedef struct lua_State VM;
#define API __declspec(dllimport)
#define SYS API int __stdcall
#define BAD ((Handle)-1)
#define LIMIT 1024
typedef struct {U attrs,time[6],hi,lo,reserved[2];W name[260],shortName[14];} Found;
_Static_assert(sizeof(Found)==592 && sizeof(Handle)==4,"win32 required");
API Handle __stdcall FindFirstFileW(const W*,Found*);
SYS FindNextFileW(Handle,Found*);
SYS FindClose(Handle);
API U __stdcall GetLastError(void);
API U __stdcall GetFileAttributesW(const W*);
API U __stdcall GetShortPathNameW(const W*,W*,U);
SYS SHGetFolderPathW(Handle,int,Handle,U,W*);
API Handle __stdcall CreateFileW(const W*,U,U,Handle,U,U,Handle);
SYS ReadFile(Handle,B*,U,U*,Handle);
SYS CloseHandle(Handle);
SYS BCryptOpenAlgorithmProvider(Handle*,const W*,const W*,U);
SYS BCryptImportKeyPair(Handle,Handle,const W*,Handle*,B*,U,U);
SYS BCryptVerifySignature(Handle,Handle,B*,U,B*,U,U);
SYS BCryptDestroyKey(Handle);
SYS BCryptCreateHash(Handle,Handle*,B*,U,B*,U,U);
SYS BCryptHashData(Handle,B*,U,U);
SYS BCryptFinishHash(Handle,B*,U,U);
SYS BCryptDestroyHash(Handle);
SYS BCryptCloseAlgorithmProvider(Handle,U);
API void lua_createtable(VM*,int,int);
API void lua_pushinteger(VM*,int);
API void lua_pushstring(VM*,const char*);
API void lua_rawset(VM*,int);
API void lua_rawseti(VM*,int,int);
#include "Key.h"
static B data[32768], manifest[373];
static W folder[LIMIT],full[LIMIT],root[LIMIT],shortpath[LIMIT];
static char ascii[LIMIT];
static const W shaName[]=L"SHA256", alg[]=L"ECDSA_P256", blob[]=L"ECCPUBLICBLOB";
typedef struct {Handle hash,key;} Crypto;
static U num(const B *p){return p[0]|(U)p[1]<<8|(U)p[2]<<16|(U)p[3]<<24;}
static int concat(W *out,const W *a,const W *b,const W *c){
    const W *parts[]={a,b,c};U n=0;
    for(int j=0;j<3;j++)for(const W *s=parts[j];*s;s++){
        if(n>=LIMIT-1)return 0;
        out[n++]=*s;
    }
    out[n]=0;return 1;
}
static int narrow(const W *s){
    U n=0;
    for(;s[n];n++){if(s[n]<32||s[n]>126||n>=LIMIT-2)return 0;ascii[n]=(char)s[n];}
    ascii[n]=0;return 1;
}
static int directoryPath(void){
    if(narrow(folder))return 1;
    U n=GetShortPathNameW(folder,shortpath,LIMIT);
    return n&&n<LIMIT&&narrow(shortpath)&&ascii[n-1]=='\\';
}
static Handle file(const W *path){
    U flags=GetFileAttributesW(path);
    if(flags==0xffffffffu||(flags&0x410))return BAD;
    return CreateFileW(path,0x80000000u,1,0,3,0x00200000,0);
}
static int signedRecord(Crypto *c){
    U n=0;Handle h=file(full);if(h==BAD)return 0;
    int ok=ReadFile(h,manifest,sizeof manifest,&n,0)&&n==372;
    CloseHandle(h);
    if(!ok||num(manifest)!=0x314c4d43u)return 0;
    B digest[32];Handle ctx=0;
    if(BCryptCreateHash(c->hash,&ctx,0,0,0,0,0)<0)return 0;
    ok=BCryptHashData(ctx,manifest,308,0)>=0&&BCryptFinishHash(ctx,digest,32,0)>=0;
    BCryptDestroyHash(ctx);
    return ok&&BCryptVerifySignature(c->key,0,digest,32,manifest+308,64,0)>=0;
}
static int verifyOpen(Crypto *c,Handle h,const B *expected);
static int verified(Crypto *c,const W *prefix,const W *ending,const B *expected){
    W stem[96],id[32];int i=0;
    for(;i<31&&manifest[20+i];i++)id[i]=manifest[20+i];
    id[i]=0;
    for(i=0;prefix[i];i++)stem[i]=prefix[i];
    for(int j=0;id[j];j++)stem[i++]=id[j];
    stem[i]=0;
    if(!concat(full,folder,stem,ending))return 0;
    Handle h=file(full);if(h==BAD)return 0;
    int ok=verifyOpen(c,h,expected);CloseHandle(h);return ok;
}
static int verifyOpen(Crypto *c,Handle h,const B *expected){
    Handle ctx=0;U total=0;B digest[32];int ok=0;
    if(BCryptCreateHash(c->hash,&ctx,0,0,0,0,0)>=0){
        U n;
        while(ReadFile(h,data,sizeof data,&n,0)){
            if(!n){ok=total&&BCryptFinishHash(ctx,digest,32,0)>=0;break;}
            total+=n;
            if(total>16777216||BCryptHashData(ctx,data,n,0)<0)break;
        }
        BCryptDestroyHash(ctx);
    }
    if(!ok)return 0;
    for(U k=0;k<32;k++)if(digest[k]!=expected[k])return 0;
    return 1;
}
static int field(U off,U length,int display){
    for(U i=0;i<length;i++){
        B ch=manifest[off+i];
        if(!ch)return i>0;
        if((ch>='A'&&ch<='Z')||(ch>='a'&&ch<='z'))continue;
        if((display||i)&&((ch>='0'&&ch<='9')||ch=='_'))continue;
        if(display&&(ch==' '||ch=='-'||ch=='.'))continue;
        return 0;
    }
    return 0;
}
static void str(VM *L,const char *k,const char *s){lua_pushstring(L,k);lua_pushstring(L,s);lua_rawset(L,-3);}
static void integer(VM *L,const char *k,U i){lua_pushstring(L,k);lua_pushinteger(L,(int)i);lua_rawset(L,-3);}
#ifdef CML_UPDATES
static U registerModule(U installed);
static void requestCatalogIcon(U target,int missing);
#ifdef CML_MANAGED
static int rememberInstance(U,U,U);
static int controller(VM *,U);
static void retireInstance(U);
#endif
static int managedProduct(const char *id);
#endif
// Optional display metadata only. The signed record still controls identity,
// ordering and installation. Icons are signed independently of these labels.
#include "ModuleIcon.h"
static int numericTag(U length,const char *tag,char *out,U components){
    U n=0,found=0;
    while(tag[n])n++;
    for(U i=0;i+2*n+5<length;i++){
        if(data[i]!='<')continue;
        U j=0;
        while(j<n && data[i+1+j]==tag[j])j++;
        if(j!=n || data[i+1+n]!='>')continue;
        if(found)return 0;
        U start=i+n+2,p=start;
        for(U part=0;part<components;part++){
            if(part && (p>=length || data[p++]!='.'))return 0;
            U first=p;
            while(p<length && data[p]>='0' && data[p]<='9')p++;
            if(p==first || p-first>(components==1?10u:4u) || (p>first+1 && data[first]=='0'))return 0;
        }
        if(p+n+3>length || data[p]!='<' || data[p+1]!='/' || data[p+n+2]!='>')return 0;
        for(j=0;j<n;j++)if(data[p+2+j]!=tag[j])return 0;
        for(j=start;j<p;j++)out[j-start]=(char)data[j];
        out[p-start]=0;
        found=1;
    }
    return found;
}
static int displayRelease(VM *L,U version,Crypto *icons){
    W id[32];U n=0;
    while(n<31 && manifest[20+n]){id[n]=manifest[20+n];n++;}
    id[n]=0;
    if(!concat(full,folder,id,L".modinfo"))return 0;
    Handle h=file(full);
    if(h==BAD)return 0;
    int ok=ReadFile(h,data,sizeof data,&n,0);
    CloseHandle(h);
    char revision[11],release[15];
    if(!ok || n>=sizeof data || !numericTag(n,"ModuleVersion",revision,1) ||
       !numericTag(n,"ReleaseVersion",release,3))return 0;
    U i=0;
    while(revision[i])i++;
    while(i){
        if((U)(revision[--i]-'0')!=version%10)return 0;
        version/=10;
    }
    if(!version){
        str(L,"releaseVersion",release);
        if(icons)return displayIcon(L,icons,n);
    }
    return 0;
}
static int record(VM *L,Crypto *c,int listing){
    if(!signedRecord(c))return 0;
    U version=num(manifest+4),api=num(manifest+8),flags=num(manifest+12);
    if(!version||version>0x7fffffffu||!api||api>65535||!(flags&39)||flags>63||((flags&16)&&!(flags&1))||
       ((flags&32)&&((flags&2)||((flags&1)&&!(flags&16))))||
       !field(20,32,0)||!field(52,48,1)||(manifest[100]&&!field(100,48,0)))return 0;
    const B *d=manifest+148;
    const char *why=0;
    if(api!=1)why="api";
    else if(!directoryPath())why="path";
    else if(((flags&1)&&!verified(c,L"Civ5",L".dll",d))||
           ((flags&2)&&(!verified(c,L"C5ML",L"Session.lua",d+32)||!verified(c,L"C5ML",L"Session.xml",d+64)))||
           ((flags&32)&&(!verified(c,L"C5ML",L"InGame.lua",d+32)||!verified(c,L"C5ML",L"InGame.xml",d+64)))||
           ((flags&4)&&(!verified(c,L"C5ML",L"Lobby.lua",d+96)||!verified(c,L"C5ML",L"Lobby.xml",d+128))))why="integrity";
    lua_createtable(L,0,12);
    str(L,"id",(char*)manifest+20);str(L,"name",(char*)manifest+52);
#ifdef CML_UPDATES
    U t=registerModule(version);
#ifdef CML_MANAGED
    if(!why && !listing && !rememberInstance(t,version,flags))why="busy";
#else
    if(flags&16)why="api";
#endif
    integer(L,"target",t);
    integer(L,"workshop",managedProduct((char*)manifest+20));
#endif
    integer(L,"version",version);integer(L,"api",api);
    int hasIcon=displayRelease(L,version,listing && !why?c:0);
#ifdef CML_UPDATES
    if(listing && t)requestCatalogIcon(t,!why && !hasIcon);
#else
    (void)hasIcon;
#endif
#if !defined(CML_UPDATES) && !defined(CML_TEST)
    if(flags&16)why="api";
#endif
    integer(L,"managed",(flags&16)!=0);
    integer(L,"enabled",flags&8);integer(L,"native",flags&1);
    integer(L,"Session",flags&2);integer(L,"Lobby",flags&4);
    integer(L,"InGame",flags&32);
    str(L,"check",(char*)manifest+100);integer(L,"expected",num(manifest+16));
    if(why)str(L,"problem",why);else if(!listing)str(L,"base",ascii);
    return 1;
}
static int collect(VM *L,Crypto *c,U *rejected,int listing){
#ifdef CML_TEST
    if(!concat(root,TEST_ROOT,L"\\",L""))return 0;
#else
    W docs[260];
    if(SHGetFolderPathW(0,5,0,0,docs)!=0||!concat(root,docs,L"\\My Games\\Sid Meier's Civilization 5\\MODS\\",L""))return 0;
#endif
    if(!concat(full,root,L"*",L""))return 0;
    Found f;
    Handle search=FindFirstFileW(full,&f);
    if(search==BAD)return GetLastError()==2;
    int count=0,ok=1;
    do{
        if(!(f.attrs&16)||(f.attrs&0x400)||f.name[0]=='.')continue;
        if(!concat(folder,root,f.name,L"\\")||!concat(full,folder,L"C5ML.module",L""))continue;
        if(GetFileAttributesW(full)==0xffffffffu)continue;
        if(count>=128||*rejected>=128){ok=0;break;}
        if(record(L,c,listing))lua_rawseti(L,-2,++count);else (*rejected)++;
    }while(FindNextFileW(search,&f));
    if(GetLastError()!=18)ok=0;
    FindClose(search);return ok;
}
#ifdef CML_UPDATES
static int scanCatalog(VM *L,int listing);
#include "WorkshopView.h"
#include "WorkshopIndex.h"
#include "../installer/UpdateBridge.h"
#include "WorkshopBrowser.h"
#ifdef CML_MANAGED
#include "Managed.h"
#endif
#endif
static int scanCatalog(VM *L,int listing){
    Crypto c={0,0};Handle algorithm=0;
    U rejected=0;int ok=0;
    lua_createtable(L,0,4);lua_pushstring(L,"items");lua_createtable(L,8,0);
    if(BCryptOpenAlgorithmProvider(&c.hash,shaName,0,0)>=0&&
       BCryptOpenAlgorithmProvider(&algorithm,alg,0,0)>=0&&
       BCryptImportKeyPair(algorithm,0,blob,&c.key,publicKey,sizeof publicKey,0)>=0)
#ifdef CML_UPDATES
        ok=collectWhenIdle(L,&c,&rejected,listing);
#else
        ok=collect(L,&c,&rejected,listing);
#endif
    lua_rawset(L,-3);
#ifdef CML_UPDATES
    browserStatus(L,&c,!listing && ok);
#endif
    if(c.key)BCryptDestroyKey(c.key);
    if(algorithm)BCryptCloseAlgorithmProvider(algorithm,0);
    if(c.hash)BCryptCloseAlgorithmProvider(c.hash,0);
    integer(L,"ok",ok);integer(L,"rejected",rejected);
#ifdef CML_UPDATES
    integer(L,"live",1);
    if(listing)return 1;
    lua_pushstring(L,"update");lua_pushcclosure(L,update,0);lua_rawset(L,-3);
#endif
    return 1;
}
__declspec(dllexport) int luaopen_C5MLCatalog(VM *L){
    return scanCatalog(L,0);
}
#ifdef CML_TEST
__declspec(dllexport) int luaopen_C5MLInventory(VM *L){
    return scanCatalog(L,1);
}
#endif
