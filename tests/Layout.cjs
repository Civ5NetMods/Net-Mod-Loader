const path=require('node:path');
const assert=require('node:assert/strict');
const {view,flip,driver}=require('./LayoutDriver.cjs');
const check=driver(__dirname);
const game=process.argv[2];
for(const [name,q,sql,caller] of [['CivilizationV.exe',0x52c05c,0x602534,0x14bad],
    ['CivilizationV_DX11.exe',0x539070,0x617074,0x14ddf],['CivilizationV_Tablet.exe',0x53b070,0x6191e4,0x14e0f]]){
    const file=path.join(game,name),b=view(file),result=check(b);
    assert.deepEqual(result.slice(0,3),[q,sql,caller]);
    assert.deepEqual(check(flip(b,0x1900)),result);
    assert.deepEqual(check(view(file,4096)).slice(0,3),[q+4096,sql+4096,caller+4096]);
    for(const i of [sql,caller-6,0])assert.equal(check(flip(b,i))[0],0);
    const moved=Buffer.from(b);
    b.copy(moved,0x2200,caller-30,caller+4);
    moved[caller-1]^=1;
    assert.deepEqual(check(moved).slice(0,3),[q,sql,0x2200+30]);
    const copy=Buffer.from(b);b.copy(copy,0x2200,caller-30,caller+4);
    assert.equal(check(copy)[0],0);
    console.log('PASS',name,'Workshop call site and SQL, moved sections, duplicate and incompatible inputs');
}
