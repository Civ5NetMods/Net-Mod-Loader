'use strict';

// One 64x64 A8R8G8B8 DDS. Each 56x32 button reads one half, inset 4 px from the left.
module.exports = function toggleTexture() {
  const size=64, pitch=size*4;
  const dds=Buffer.alloc(128+pitch*size);
  dds.write('DDS ');
  // DDS_HEADER with pitch, DDS_PIXELFORMAT (RGB + alpha), DDSCAPS_TEXTURE.
  [124,0x100f,size,size,pitch].forEach((value,i)=>dds.writeUInt32LE(value,4+i*4));
  [32,0x41,0,32,0xff0000,0xff00,0xff,0xff000000,0x1000]
    .forEach((value,i)=>dds.writeUInt32LE(value,76+i*4));

  // Sample the capsule, thumb and soft shadow at 8x resolution for smooth edges.
  const samples=8;
  for(let row=0;row<size;row++) {
    const on=row<32, thumb=on?11:-11;
    const base=on?[93,183,43]:[149,157,166];
    for(let col=0;col<size;col++) {
      let r=0,g=0,b=0,a=0;
      for(let j=0;j<samples;j++) for(let i=0;i<samples;i++) {
        const x=col-32+(i+0.5)/samples, y=(row%32)-16+(j+0.5)/samples;
        const edge=Math.hypot(Math.max(0,Math.abs(x)-11),y)-14;
        if(edge>0) continue;
        a++;
        const dx=x-thumb;
        if(dx*dx+y*y<=121) {
          const white=251-0.36*y;
          r+=white; g+=white; b+=white;
        } else {
          const distance=Math.max(0,Math.hypot(dx,y-1)-11);
          const shade=1-0.23*Math.exp(-distance*distance/5);
          const light=-0.65*y-17*Math.max(0,edge+1);
          r+=(base[0]+light)*shade;
          g+=(base[1]+light)*shade;
          b+=(base[2]+light)*shade;
        }
      }
      // Straight alpha. Extend the track color into transparent texels for filtering.
      const offset=128+row*pitch+col*4;
      dds[offset]=a?Math.round(b/a):base[2];
      dds[offset+1]=a?Math.round(g/a):base[1];
      dds[offset+2]=a?Math.round(r/a):base[0];
      dds[offset+3]=Math.round(255*a/(samples*samples));
    }
  }
  return dds;
};
