// Rasterize the three folded leaves in the title mark at Windows taskbar sizes.
import {zlibSync, strToU8} from 'fflate';
const be=n=>Buffer.from([n>>>24,(n>>>16)&255,(n>>>8)&255,n&255]);
function chunk(kind,payload){
  const body=Buffer.concat([strToU8(kind),payload]);
  let crc=-1;
  for(const b of body){crc^=b;for(let i=0;i<8;i++)crc=(crc>>>1)^((crc&1)?0xedb88320:0);}
  return Buffer.concat([be(payload.length),body,be(~crc)]);
}
function pixel(x,y){
  if(y>2+Math.abs(x-16)*.36 && y<13-Math.abs(x-16)*.43 && Math.abs(x-16)<14)return [17,96,82];
  if(x>=2 && x<=14 && y>=11+(x-2)*.42 && y<=24+(x-2)*.5)return [72,153,134];
  if(x>=18 && x<=30 && y>=16-(x-18)*.42 && y<=30-(x-18)*.5){
    return x>=22 && x<=26 && y<20+Math.abs(x-24)*.67?[242,187,93]:[17,96,82];
  }
}
function image(w){
  const bytes=[];
  for(let j=0;j<w;j++){
    bytes.push(0);
    for(let i=0;i<w;i++){
      let n=0,r=0,g=0,b=0;
      for(let k=0;k<16;k++){
        const p=pixel((i+((k%4)+.5)/4)*32/w,(j+(Math.floor(k/4)+.5)/4)*32/w);
        if(p){n++;r+=p[0];g+=p[1];b+=p[2];}
      }
      bytes.push(r/n,g/n,b/n,n*255/16);
    }
  }
  return Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk("IHDR",Buffer.concat([be(w),be(w),Buffer.from([8,6,0,0,0])])),chunk("IDAT",zlibSync(new Uint8Array(bytes))),chunk("IEND",Buffer.alloc(0))]);
}
export function icon(){
  const sizes=[16,32,48,64,128,256],images=sizes.map(image);
  let offset=6+16*images.length;
  const index=images.map((img,i)=>{
    const w=sizes[i],record=Buffer.from([w,w,0,0,1,0,32,0]);
    const entry=Buffer.concat([record,be(img.length).reverse(),be(offset).reverse()]);
    offset+=img.length;
    return entry;
  });
  return Buffer.concat([Buffer.from([0,0,1,0,images.length,0]),...index,...images]);
}
