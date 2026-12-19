# Windows PowerShell x86. No Steam client, game process or player database needed.
param([string]$LLVM=$env:CIV5_LLVM)
$ErrorActionPreference='Stop'
if([IntPtr]::Size -ne 4){throw 'Use 32-bit Windows PowerShell'}
$root=Split-Path $PSScriptRoot
$lab=Join-Path $env:TEMP ('C5ML-view-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($lab)
Push-Location -LiteralPath $lab
try{
@"
typedef unsigned int U;
typedef unsigned char B;
#include "WorkshopView.h"
// Independent Civ V 1.0.3.279 input. Do not construct test rows with the
// consumer's own struct size or offsets, which would mask a stride error.
_Static_assert(sizeof(WorkshopDetail)==0x2618, "Unexpected Civ V record stride");
static const Publication managed[]={{"HostGuard",3858250185u,0},{"AnotherMod",42,2}};
static U details[4][0x2618/4];
__declspec(dllexport) int TestView(U low,U high,U consumer,U stamp,U duplicates,char *text){
    if(workshopCount(0)!=0 || workshopCount(9752)!=1 || workshopCount(19504)!=2 ||
       workshopCount(19520)!=-1 || workshopCount(19503)!=-1)return -2;
    details[0][2]=3858250019u;
    details[1][2]=low;details[1][3]=high;
    details[1][5]=consumer;details[1][0]=1;details[1][8188/4]=stamp;
    details[2][2]=duplicates?low:98765;
    details[2][0]=1;details[2][5]=8930;
    details[3][2]=3858250185u;details[3][3]=1;
    // First exercise the actual two-item profile, then check extra rows.
    int first=workshopView((const WorkshopDetail*)details,workshopCount(19504),managed,2,text);
    int all=workshopView((const WorkshopDetail*)details,workshopCount(sizeof details),managed,2,text);
    return !duplicates && first!=all ? -3 : all;
}
static WorkshopIndex index;
static WorkshopDetail many[WORKSHOP_MAX];
__declspec(dllexport) int TestMany(U count,char *text){
    index.magic=0x31574d4e;
    if(count==2){
        index.ids[0]=managed[0];index.ids[1]=managed[1];
    }else{
        count=WORKSHOP_MAX;
        for(U i=0;i<count;i++){
            Publication *p=index.ids+i;
            for(U j=0;j<31;j++)p->product[j]='X';
            p->product[1]='A'+i/26;p->product[2]='A'+i%26;
            p->high=0x7fffffffu;p->low=0xffffffffu-i;
        }
    }
    if(validIndex(&index,4+40*count)!=count || !listedProduct(index.ids,count,index.ids[1].product))return -7;
    for(U i=0;i<count;i++){
        many[i].result=1;many[i].consumer=8930;
        many[i].low=index.ids[i].low;many[i].high=index.ids[i].high;
        many[i].updated=0xffffffffu-i;
    }
    int result=workshopView(many,count,index.ids,count,text);
    index.ids[0].product[0]=39;
    if(validIndex(&index,4+40*count))return -8;
    return result;
}
"@ | Set-Content -LiteralPath View.c -Encoding ASCII
& "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -I "$root\src" -c View.c -o View.o
if($LASTEXITCODE){throw 'C test compilation failed'}
& "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /out:View.dll View.o
if($LASTEXITCODE){throw 'C test link failed'}
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class ViewTest {
 [DllImport(@"$lab\View.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int TestView(uint low,uint high,uint app,uint stamp,uint twice,[Out]byte[] text);
 [DllImport(@"$lab\View.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int TestMany(uint count,[Out]byte[] text);
 public static string Many(uint count){
  var text=new byte[25928];
  if(TestMany(count,text)!=count)throw new Exception("Batch size "+count);
  return System.Text.Encoding.ASCII.GetString(text).TrimEnd('\0');
 }
 public static string Read(uint low,uint high,uint app,uint stamp,uint twice,int expected){
  var text=new byte[25928];
  int rc=TestView(low,high,app,stamp,twice,text);
  if(rc!=expected)throw new Exception("View result "+rc);
  return System.Text.Encoding.ASCII.GetString(text).TrimEnd('\0');
 }
}
"@
$id=[uint32]3858250185
$absent=[ViewTest]::Read($id,1,8930,10,0,0)
$present=[ViewTest]::Read($id,0,8930,1797668953,0,1)
[void][ViewTest]::Read($id,0,8930,10,1,-1)
[void][ViewTest]::Read($id,0,777,10,0,-1)
if(![ViewTest]::Read($id,0,8930,[uint32]::MaxValue,0,1).EndsWith("4294967295")){throw 'Truncated timestamp'}
$sql=@"
CREATE TABLE SteamWorkshopSubscribedFiles(PublishedFileId INTEGER PRIMARY KEY,FileName TEXT,Title TEXT,State TEXT,LastUpdated INTEGER);
INSERT INTO SteamWorkshopSubscribedFiles VALUES(3858250019,'l','Loader','Installed',20),(8153217481,'a','Host Guard','Invalid',15),(999,'b','External','Subscribed',12);
"@
foreach($state in 'Missing','Installed','Invalid','NeedsUpdate','Downloaded','Subscribed'){
 $sql+="DELETE FROM SteamWorkshopSubscribedFiles WHERE PublishedFileId=$id;"
 if($state -ne 'Missing'){$sql+="INSERT INTO SteamWorkshopSubscribedFiles VALUES($id,'s','Host Guard','$state',2);"}
 $sql+="SELECT count(*) FROM ($absent) WHERE PublishedFileId=$id;"
 $sql+="SELECT count(*) FROM ($present) WHERE PublishedFileId=$id AND State='Installed' AND LastUpdated=1797668953;"
 foreach($view in $absent,$present){
    $sql+="SELECT count(*) FROM ($view) WHERE (PublishedFileId=3858250019 AND State='Installed') OR (PublishedFileId=8153217481 AND State='Invalid') OR (PublishedFileId=999 AND State='Subscribed');"
 }
 $sql+="SELECT coalesce((SELECT State FROM SteamWorkshopSubscribedFiles WHERE PublishedFileId=$id),'Missing');"
}
$expected=foreach($state in 'Missing','Installed','Invalid','NeedsUpdate','Downloaded','Subscribed'){ "0,1,3,3,$state" }
$both=[ViewTest]::Many(2)
$full=[ViewTest]::Many(129)
$sql+="INSERT INTO SteamWorkshopSubscribedFiles VALUES(8589934634,'b','Another','Invalid',15);"
$sql+="SELECT count(*) FROM ($both) WHERE (PublishedFileId=8589934634 AND LastUpdated=4294967294) OR (PublishedFileId=$id AND LastUpdated=4294967295);"
$sql+="SELECT count(*) FROM ($absent) WHERE PublishedFileId=8589934634 OR PublishedFileId=$id;"
$sql+="SELECT count(*) FROM ($present) WHERE PublishedFileId=8589934634 OR PublishedFileId=$id;"
$sql+="SELECT count(*) FROM ($full) WHERE PublishedFileId BETWEEN 9223372036854775679 AND 9223372036854775807;"
$expected+=@('2','0','1','129')
$actual=$sql | sqlite3 -batch -bail ':memory:'
if($LASTEXITCODE -or ($actual -join ',') -cne ($expected -join ',')){throw "Unexpected rows $actual"}
"PASS x86 Workshop view for 2 and 129 publications, SQLite, both subscription states x six local states, third-party and loader, 64-bit ID, invalid input"
}finally{Pop-Location}
