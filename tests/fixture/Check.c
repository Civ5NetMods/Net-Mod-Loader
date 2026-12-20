// Input is a read-only copy of PE data from the test driver. No game code runs.
#define CIV5_OFFLINE_LAYOUT
#include "Civ5Image.h"
#include "LayoutCases.h"
__declspec(dllimport) void *__stdcall GetStdHandle(int);
__declspec(dllimport) int __stdcall ReadFile(void*,void*,unsigned,unsigned*,void*);
__declspec(dllimport) int __stdcall WriteFile(void*,const void*,unsigned,unsigned*,void*);
static unsigned char image[16*1024*1024];
static unsigned result[40];
int run(void){
    void *in=GetStdHandle(-10);
    unsigned n=0,r=0;
    while(n<sizeof image && ReadFile(in,image+n,sizeof image-n,&r,0) && r)n+=r;
    if(n<4096)return 1;
    CivImage im;
    if(ciSections(&im,image,0,0x10000000) && im.ro.end<=n){
        im.origin=ciWord(image+ciWord(image+60)+52);
        layoutCases(&im,result);
    }
    return !(WriteFile(GetStdHandle(-11),result,sizeof result,&r,0) && r==sizeof result);
}
