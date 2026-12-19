// The worker writes a signed binary projection of versions.json atomically.
// Keep the previous verified list until an entire replacement is available.
typedef struct {WorkshopIndex index; B tail[65];} IndexFile;
static WorkshopIndex publications;
static U publicationCount;
static Handle publicationsLock;
API void __stdcall AcquireSRWLockExclusive(Handle *);
API void __stdcall ReleaseSRWLockExclusive(Handle *);
API Handle __stdcall GetProcessHeap(void);
API void *__stdcall HeapAlloc(Handle,U,U);
SYS HeapFree(Handle,U,void *);

static int verifyIndex(B *bytes,U n){
    Handle algorithm=0,key=0,hash=0,ctx=0;B digest[32];
    int ok=BCryptOpenAlgorithmProvider(&algorithm,alg,0,0)>=0 &&
        BCryptImportKeyPair(algorithm,0,blob,&key,updatesKey,sizeof updatesKey,0)>=0 &&
        BCryptOpenAlgorithmProvider(&hash,shaName,0,0)>=0 &&
        BCryptCreateHash(hash,&ctx,0,0,0,0,0)>=0 &&
        BCryptHashData(ctx,bytes,n,0)>=0 && BCryptFinishHash(ctx,digest,32,0)>=0 &&
        BCryptVerifySignature(key,0,digest,32,bytes+n,64,0)>=0;
    if(ctx)BCryptDestroyHash(ctx);
    if(hash)BCryptCloseAlgorithmProvider(hash,0);
    if(key)BCryptDestroyKey(key);
    if(algorithm)BCryptCloseAlgorithmProvider(algorithm,0);
    return ok;
}
static void refreshPublications(void){
    W local[260],path[LIMIT];
    IndexFile *buf=HeapAlloc(GetProcessHeap(),0,sizeof(IndexFile));
    U count=0,n=0;
    if(buf && workshopCache[0] && !SHGetFolderPathW(0,28,0,0,local) && concat(path,local,workshopCache,L"")){
        Handle f=file(path);
        if(f!=BAD){
            if(ReadFile(f,(B*)buf,sizeof(*buf),&n,0) && n>64 && n<=sizeof(WorkshopIndex)+64 &&
               verifyIndex((B*)buf,n-64))count=validIndex(&buf->index,n-64);
            CloseHandle(f);
        }
    }
    AcquireSRWLockExclusive(&publicationsLock);
    if(count){
        for(U i=0;i<n-64;i++)((B*)&publications)[i]=((B*)buf)[i];
        publicationCount=count;
    }else if(!publicationCount){
        for(U i=0;i<sizeof(workshopSeed);i++)((B*)&publications)[i]=workshopSeed[i];
        publicationCount=validIndex(&publications,sizeof workshopSeed);
    }
    ReleaseSRWLockExclusive(&publicationsLock);
    if(buf)HeapFree(GetProcessHeap(),0,buf);
}
static int managedProduct(const char *id){
    AcquireSRWLockExclusive(&publicationsLock);
    int ok=listedProduct(publications.ids,publicationCount,id);
    ReleaseSRWLockExclusive(&publicationsLock);
    return ok;
}
