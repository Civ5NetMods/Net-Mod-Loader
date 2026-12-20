#pragma once
#include "Civ5Image.h"
typedef struct {unsigned query,select,caller;} BrowserBuild;
// The Workshop job loads Execute, the SELECT and the two stack locals in
// one block. Validate that call site and the exact stock query together.
static int workshopLayout(const CivImage *im,BrowserBuild *out){
    static const unsigned short moves[]={2,9};
    unsigned found=0;
    for(unsigned p=im->code.start;p<=im->code.end-34;p++){
        if(im->bytes[p]!=0x8b || im->bytes[p+1]!=0x1d ||
           !ciShape(im,p,34,0x7dc454bf,CIV_MOVES(moves)))continue;
        unsigned query=ciAbs(im,p+2),sql=ciAbs(im,p+9);
        if((query&3) || !ciIn(im->ro,query,4) || !ciIn(im->ro,sql,sizeof workshopSelect))continue;
        unsigned j=0;
        while(j<sizeof workshopSelect && im->bytes[sql+j]==(CivByte)workshopSelect[j])j++;
        if(j!=sizeof workshopSelect)continue;
        if(found)return 0;
        found=1;out->query=query;out->select=sql;out->caller=p+30;
    }
    return found!=0;
}
