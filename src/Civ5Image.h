#pragma once
// Read-only views of the three sections used by the Win32 Civilization V SDK.
// All offsets are relative to the supplied loaded image, including in tests.
typedef unsigned char CivByte;
typedef struct {unsigned start,end;} CivRange;
typedef struct {
    const CivByte *bytes;
    unsigned origin;
    CivRange code,ro,data;
    unsigned (*original)(unsigned entry,unsigned observed);
} CivImage;
static inline unsigned ciWord(const CivByte *p){
    unsigned v;__builtin_memcpy(&v,p,4);return v;
}
static inline int ciIn(CivRange r,unsigned p,unsigned n){
    return p>=r.start && p<=r.end && n<=r.end-p;
}
static inline unsigned ciAbs(const CivImage *im,unsigned operand){
    unsigned v=ciWord(im->bytes+operand);
    if(im->original && ciIn(im->ro,operand,4) && !ciIn(im->code,v-im->origin,1))
        v=im->original(im->origin+operand,v);
    return v-im->origin;
}
static inline unsigned ciCall(const CivImage *im,unsigned op){
    return op+5+ciWord(im->bytes+op+1);
}
static inline int ciSections(CivImage *im,const CivByte *bytes,unsigned origin,unsigned limit){
    if(!bytes || limit<4096 || (ciWord(bytes)&65535)!=0x5a4d)return 0;
    unsigned pe=ciWord(bytes+60);
    if(pe<64 || pe>3800)return 0;
    const CivByte *p=bytes+pe;
    unsigned count=ciWord(p+4)>>16,opts=ciWord(p+20)&65535,size=ciWord(p+80);
    if(ciWord(p)!=0x4550 || (ciWord(p+4)&65535)!=0x14c || (ciWord(p+24)&65535)!=267 ||
       count<3 || count>32 || opts<96 || opts>512 || pe+24+opts+40*count>4096 ||
       size>limit || size>0x10000000 || size+origin<origin)return 0;
    im->bytes=bytes;im->origin=origin;im->original=0;
    CivRange *parts[]={&im->code,&im->ro,&im->data};
    unsigned flags[]={0x60000000u,0x40000000u,0xc0000000u},end=4096;
    for(unsigned i=0;i<3;i++){
        const CivByte *s=p+24+opts+40*i;
        unsigned n=ciWord(s+8),r=ciWord(s+12);
        if((ciWord(s+36)&0xe0000000)!=flags[i] || r<end || r>=size || n<4096 || n>size-r)return 0;
        parts[i]->start=r;parts[i]->end=end=r+n;
    }
    return 1;
}
#ifndef CIV5_OFFLINE_LAYOUT
#ifndef CIV5_PAGE_DEFINED
typedef struct {void *base,*allocation; unsigned initial,size,state,protect,type;} CivPage;
#ifdef __cplusplus
extern "C"
#endif
__declspec(dllimport) unsigned __stdcall VirtualQuery(const void *,CivPage *,unsigned);
#endif
static inline int ciReadable(const CivByte *base,unsigned r,unsigned n){
    while(n){
        CivPage m;
        if(VirtualQuery(base+r,&m,sizeof m)!=sizeof m || m.allocation!=base || m.type!=0x1000000 ||
           m.state!=0x1000 || (m.protect&0x100) || !(m.protect&0xee))return 0;
        unsigned delta=(unsigned)(base+r)-(unsigned)m.base;
        if(delta>=m.size)return 0;
        unsigned span=m.size-delta;
        if(span>=n)return 1;
        r+=span;n-=span;
    }
    return 1;
}
static inline int ciLoaded(CivImage *im,const void *base){
    const CivByte *bytes=(const CivByte*)base;
    return bytes && ciReadable(bytes,0,4096) && ciSections(im,bytes,(unsigned)base,0x10000000) &&
        ciReadable(bytes,im->code.start,im->code.end-im->code.start) &&
        ciReadable(bytes,im->ro.start,im->ro.end-im->ro.start);
}
#endif
// Local instruction layout tag (FNV-1a), never used for authenticity. Only
// skip named 32-bit operands that can move with the linker. The caller checks
// the relevant destinations, data types, and relationships independently.
static inline int ciShape(const CivImage *im,unsigned at,unsigned length,unsigned tag,
                          const unsigned short *moves,unsigned count){
    if(!ciIn(im->code,at,length))return 0;
    unsigned h=2166136261u,k=0;
    for(unsigned i=0;i<length;){
        if(k<count && moves[k]==i){++k;i+=4;continue;}
        h=(h^im->bytes[at+i++])*16777619u;
    }
    return k==count && h==tag;
}
#define CIV_MOVES(a) (a),(sizeof(a)/sizeof((a)[0]))
static inline unsigned ciSingleSlot(const CivImage *im,unsigned method){
    if(!ciIn(im->code,method,1))return 0;
    unsigned found=0;
    for(unsigned i=im->ro.start;i<=im->ro.end-4;i+=4){
        if(ciAbs(im,i)!=method)continue;
        if(found)return 0;
        found=i;
    }
    return found;
}
