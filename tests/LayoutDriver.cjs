// Shared Win32 offline fixture. The input files are never executed or edited.
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process');
const assert=require('node:assert/strict');
function driver(tests,llvm=process.env.CIV5_LLVM){
    const cwd=path.resolve(tests,'../out/layout-tests');
    fs.mkdirSync(cwd,{recursive:true});
    const tool=(name,args)=>cp.execFileSync(path.join(llvm,name+'.exe'),args,{cwd,stdio:'inherit'});
    fs.writeFileSync(path.join(cwd,'Win.def'),'LIBRARY kernel32.dll\nEXPORTS\nGetStdHandle@4\nReadFile@20\nWriteFile@20\n');
    tool('llvm-dlltool',['-m','i386','-k','-d','Win.def','-l','Win.lib']);
    tool('clang',['--target=i686-pc-windows-msvc','-std=c11','-ffreestanding','-O2','-Wall','-Wextra','-Werror',
        '-I',tests,'-I',path.resolve(__dirname,'../src'),'-c',path.join(__dirname,'fixture','Check.c'),'-o','Check.o']);
    tool('ld.lld',['-flavor','link','/entry:run','/machine:x86','/nodefaultlib','/subsystem:console','/out:Check.exe','Check.o','Win.lib']);
    return function check(input){
        const b=cp.execFileSync(path.join(cwd,'Check.exe'),[],{input,cwd});
        assert.equal(b.length,160);
        return Array.from({length:40},(_,i)=>b.readUInt32LE(i*4));
    };
}
function view(file,shift=0){
    const raw=fs.readFileSync(file),pe=raw.readUInt32LE(60);
    assert.equal(raw.readUInt16LE(pe+4),0x14c);
    const src=pe+24+raw.readUInt16LE(pe+20);
    const data=Buffer.alloc(raw.readUInt32LE(src+92)+shift);
    raw.copy(data,0,0,4096);
    // Simulate a linker inserting space before .text. RVAs change, actual VAs
    // and relative displacements remain consistent with one another.
    for(let i=0;i<raw.readUInt16LE(pe+6);i++){
        const s=src+40*i,rva=raw.readUInt32LE(s+12)+shift,from=raw.readUInt32LE(s+20);
        data.writeUInt32LE(rva,s+12);
        if(i<2)raw.copy(data,rva,from,from+raw.readUInt32LE(s+16));
    }
    data.writeUInt32LE(raw.readUInt32LE(pe+52)-shift,pe+52);
    data.writeUInt32LE(raw.readUInt32LE(pe+80)+shift,pe+80);
    return data;
}
function flip(b,i){const copy=Buffer.from(b);copy[i]^=1;return copy;}
module.exports={driver,view,flip};
