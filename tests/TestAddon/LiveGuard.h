// Only the specific signed fixture used when building this local test is accepted.
// Keep it read-locked through Lua's load, then let the child VM own its lifetime.
typedef unsigned int U;
typedef unsigned char B;
typedef unsigned short W;
typedef void *Handle;
API Handle __stdcall CreateFileW(const W*,U,U,Handle,U,U,Handle);
API int __stdcall ReadFile(Handle,B*,U,U*,Handle);
API int __stdcall CloseHandle(Handle);
API int __stdcall BCryptOpenAlgorithmProvider(Handle*,const W*,const W*,U);
API int __stdcall BCryptHash(Handle,B*,U,B*,U,B*,U);
API int __stdcall BCryptCloseAlgorithmProvider(Handle,U);
static Handle verifiedFixture(void){
    static B bytes[TEST_SIZE+1];
    static const B expected[32]=TEST_HASH;
    B digest[32];
    U n=0;
    Handle provider=0;
    Handle h=CreateFileW(TEST_WIDE,0x80000000u,1,0,3,0x00200000,0);
    if(h==(Handle)-1)return 0;
    if(ReadFile(h,bytes,sizeof bytes,&n,0) && n==TEST_SIZE &&
       BCryptOpenAlgorithmProvider(&provider,L"SHA256",0,0)>=0){
        int ok=BCryptHash(provider,0,0,bytes,n,digest,sizeof digest)>=0;
        BCryptCloseAlgorithmProvider(provider,0);
        if(ok){
            for(U i=0;i<32;i++)if(digest[i]!=expected[i])ok=0;
            if(ok)return h;
        }
    }
    CloseHandle(h);
    return 0;
}
