// Civ V Workshop reconciliation. The original published-file list and the
// persistent SteamWorkshop* tables stay untouched. For the comparison only,
// omit the managed local row and, if subscribed, mirror the remote timestamp.
// No SQL from the network, account, profile, Lua or catalogue is accepted.
#ifndef C5ML_WORKSHOP_VIEW
#define C5ML_WORKSHOP_VIEW
// The in-game list uses the 32-bit Civ V record layout, not the publishing tool's.
enum { DETAIL_BYTES=0x2618 };
typedef struct {
    U result, reserved, low, high, creator, consumer;
    B beforeTime[8188-24];
    U updated;
    B rest[DETAIL_BYTES-8192];
} WorkshopDetail;
_Static_assert(sizeof(WorkshopDetail)==DETAIL_BYTES, "Civ V RemoteStorage record size");
_Static_assert(__builtin_offsetof(WorkshopDetail,low)==8 &&
               __builtin_offsetof(WorkshopDetail,consumer)==20 &&
               __builtin_offsetof(WorkshopDetail,updated)==8188, "Civ V Workshop fields");
static int workshopCount(U bytes){
    return bytes%DETAIL_BYTES || bytes/DETAIL_BYTES>100000 ? -1 : (int)(bytes/DETAIL_BYTES);
}
static const char workshopSelect[]="SELECT * FROM SteamWorkshopSubscribedFiles";
enum { WORKSHOP_MAX=129, WORKSHOP_QUERY_SIZE=128+WORKSHOP_MAX*200 };
typedef struct { char product[32]; U low,high; } Publication;
_Static_assert(sizeof(Publication)==40,"Workshop index layout");
typedef struct {U magic; Publication ids[WORKSHOP_MAX];} WorkshopIndex;

static U validIndex(const WorkshopIndex *index,U bytes){
    if(bytes<44 || bytes>sizeof(*index) || (bytes-4)%40 || index->magic!=0x31574d4e)return 0;
    U count=(bytes-4)/40;
    for(U i=0;i<count;i++){
        const Publication *p=index->ids+i;
        if((!p->low && !p->high) || p->high>0x7fffffffu || (!p->high && p->low==3858250019u))return 0;
        U j=0;
        for(;j<32 && p->product[j];j++){
            char ch=p->product[j];
            if((ch>='a'&&ch<='z')||(ch>='A'&&ch<='Z')||(j&&((ch>='0'&&ch<='9')||ch=='_')))continue;
            return 0;
        }
        if(!j || j==32)return 0;
        for(;j<32;j++)if(p->product[j])return 0;
        for(U k=0;k<i;k++){
            const Publication *q=index->ids+k;
            if(q->low==p->low && q->high==p->high)return 0;
            j=0;
            while(j<32 && p->product[j]==q->product[j])j++;
            if(j==32)return 0;
        }
    }
    return count;
}
static int listedProduct(const Publication *ids,U count,const char *id){
    for(U i=0;i<count;i++){
        U j=0;
        while(j<32 && id[j]==ids[i].product[j]){
            if(!id[j])return 1;
            j++;
        }
    }
    return 0;
}
// Base 65536 long division avoids a 64-bit CRT dependency on x86.
static char *workshopNumber(char *out,U low,U high){
    char digits[20];U used=0;
    do{
        U mid=((high%10)<<16)|(low>>16);
        U last=((mid%10)<<16)|(low&65535);
        high/=10;low=((mid/10)<<16)|(last/10);
        digits[used++]=(char)('0'+last%10);
    }while(high||low);
    while(used)*out++=digits[--used];
    return out;
}
static char *workshopText(char *out,const char *text){
    while(*text)*out++=*text++;
    return out;
}
// Only validated alphanumeric product IDs, decimal integers and literals
// enter this temporary SELECT. No Workshop titles, filenames or release notes.
static int workshopView(const WorkshopDetail *rows,U count,const Publication *ids,U size,char *out){
    if(!size || size>WORKSHOP_MAX)return -1;
    U stamps[WORKSHOP_MAX];B matched[WORKSHOP_MAX];
    for(U i=0;i<size;i++)matched[i]=0;
    int seen=0;
    for(U i=0;i<count;i++){
        for(U j=0;j<size;j++){
            if(rows[i].low!=ids[j].low || rows[i].high!=ids[j].high)continue;
            if(matched[j] || rows[i].consumer!=8930 || rows[i].result!=1)return -1;
            matched[j]=1;stamps[j]=rows[i].updated;seen++;break;
        }
    }
    char *p=workshopText(out,workshopSelect);
    p=workshopText(p," WHERE PublishedFileId NOT IN (");
    for(U i=0;i<size;i++){
        if(i)*p++=',';
        p=workshopNumber(p,ids[i].low,ids[i].high);
    }
    *p++=')';
    for(U i=0;i<size;i++)if(matched[i]){
        if((U)(p-out)>WORKSHOP_QUERY_SIZE-180)return -1;
        p=workshopText(p," UNION ALL SELECT ");
        p=workshopNumber(p,ids[i].low,ids[i].high);
        p=workshopText(p,",'");p=workshopText(p,ids[i].product);
        p=workshopText(p,".civ5mod','");p=workshopText(p,ids[i].product);
        p=workshopText(p,"','Installed',");
        p=workshopNumber(p,stamps[i],0);
    }
    *p=0;
    return seen;
}
#endif
