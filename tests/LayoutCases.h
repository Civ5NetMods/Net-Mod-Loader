#define C5ML_WORKSHOP_VIEW
static const char workshopSelect[]="SELECT * FROM SteamWorkshopSubscribedFiles";
#include "../src/WorkshopLayout.h"
static void layoutCases(const CivImage *im,unsigned *out){
    BrowserBuild b;
    if(workshopLayout(im,&b)){out[0]=b.query;out[1]=b.select;out[2]=b.caller;}
}
