#pragma once
// Optional signed BGRA pixels in a .modinfo comment. The module supplies
// neither a texture header nor a filename. Only the list scan needs a texture.
SYS CreateDirectoryW(const W*,Handle);
SYS WriteFile(Handle,const B*,U,U*,Handle);
enum {IconSide=43,IconPixels=43*43*4,IconBytes=128+64*64*4};
static struct { U header[32]; B pixels[64*64*4]; } iconSheet={
    {0x20534444,124,0x100f,64,64,256,[19]=32,0x41,0,32,0xff0000,0xff00,0xff,0xff000000,0x1000},{0}
};
static B iconInput[64+IconPixels];
static W iconDir[LIMIT],iconPath[LIMIT];
static int iconNibble(B c){
    if(c>='0'&&c<='9')return c-'0';
    return c>='A'&&c<='F'?c-'A'+10:-1;
}
static int iconRead(U length){
    static const char tag[]="<!--C5MLIcon1:";
    U at=0;
    for(U i=0;i+sizeof tag-1<=length;i++){
        if(data[i]!='<')continue;
        U k=1;
        while(k<sizeof tag-1 && data[i+k]==tag[k])k++;
        if(k!=sizeof tag-1)continue;
        if(at)return 0;
        at=i+k;
    }
    if(!at || at+sizeof iconInput*2+3>length)return 0;
    for(U i=0;i<sizeof iconInput;i++){
        int hi=iconNibble(data[at++]),lo=iconNibble(data[at++]);
        if(hi<0 || lo<0)return 0;
        iconInput[i]=(B)(hi*16+lo);
    }
    return data[at]=='-' && data[at+1]=='-' && data[at+2]=='>';
}
static int iconVerify(Crypto *c,B *digest){
    static B domain[]="C5MLIcon1:";
    Handle h=0;
    if(BCryptCreateHash(c->hash,&h,0,0,0,0,0)<0)return 0;
    int ok=BCryptHashData(h,domain,sizeof domain-1,0)>=0 && BCryptHashData(h,manifest,308,0)>=0 &&
        BCryptHashData(h,iconInput+64,IconPixels,0)>=0 && BCryptFinishHash(h,digest,32,0)>=0;
    BCryptDestroyHash(h);
    if(!ok || BCryptVerifySignature(c->key,0,digest,32,iconInput,64,0)<0)return 0;
    for(U y=0;y<IconSide;y++)for(U x=0;x<IconSide*4;x++)
        iconSheet.pixels[y*256+x]=iconInput[64+y*IconSide*4+x];
    if(BCryptCreateHash(c->hash,&h,0,0,0,0,0)<0)return 0;
    ok=BCryptHashData(h,(B*)&iconSheet,IconBytes,0)>=0 && BCryptFinishHash(h,digest,32,0)>=0;
    BCryptDestroyHash(h);
    return ok;
}
static int iconCache(Crypto *c,const B *digest,int remote){
    static const W digits[]=L"0123456789abcdef";
    W name[65];
    for(U i=0;i<32;i++){
        name[2*i]=digits[digest[i]>>4];name[2*i+1]=digits[digest[i]&15];
    }
    name[64]=0;
#ifdef CML_TEST
    if(!concat(iconDir,TEST_ROOT,L"\\.icons",L""))return 0;
#else
    W local[260];
    if(SHGetFolderPathW(0,0x1c,0,0,local)!=0 || !concat(iconDir,local,L"\\Civ5NetModIcons",L""))return 0;
#endif
    if(remote){
        if((GetFileAttributesW(iconDir)&0x410)!=0x10 ||
           !concat(full,iconDir,L"\\Catalog",L"") || !concat(iconDir,full,L"",L""))return 0;
    }else if(!CreateDirectoryW(iconDir,0) && GetLastError()!=183)return 0;
    if((GetFileAttributesW(iconDir)&0x410)!=0x10 || !concat(full,iconDir,L"\\",name) ||
       !concat(iconPath,full,L".dds",L""))return 0;
    Handle h=file(iconPath);
    if(h==BAD){
        if(remote)return 0;
        // CREATE_NEW, no overwrite even if the existing path is untrusted.
        h=CreateFileW(iconPath,0x40000000u,0,0,1,0x00200000,0);
        if(h==BAD)return 0;
        U n=0;
        int written=WriteFile(h,(const B*)&iconSheet,IconBytes,&n,0) && n==IconBytes;
        CloseHandle(h);
        if(!written)return 0;
        h=file(iconPath);
        if(h==BAD)return 0;
    }
    int valid=verifyOpen(c,h,digest);
    CloseHandle(h);
    return valid;
}
static int displayIconPath(VM *L){
    // Called after the display fields have been read. The listing never exposes base.
    if(!narrow(iconPath)){
        U n=GetShortPathNameW(iconPath,shortpath,LIMIT);
        if(!n || n>=LIMIT || !narrow(shortpath))return 0;
    }
    str(L,"icon",ascii);
    return 1;
}
static int displayIcon(VM *L,Crypto *c,U length){
    B digest[32];
    return iconRead(length) && iconVerify(c,digest) && iconCache(c,digest,0) && displayIconPath(L);
}
