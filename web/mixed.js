import {cleanLines} from "./translate.js";

// Paddle reads the prose as plain text. Only restore short inline symbols
// when the same spelling and subscript occur in a nearby pix2tex equation.
const greek=Object.fromEntries("alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho sigmaf sigma tau upsilon phi chi psi omega".split(" ")
  .map((name,i)=>["\\"+name,String.fromCharCode(0x3b1+i)]));
function aliases(tex){
  const found=new Map();
  function remember(flat,math){
    if(found.has(flat)&&found.get(flat)!==math)found.set(flat,null);
    else found.set(flat,math);
  }
  for(const [,cmd,arg] of tex.matchAll(/\\(hat|tilde)\{([a-zA-Z])\}/g))
    remember((arg+(cmd==="hat"?"\u0302":"\u0303")).normalize("NFC"),"\\"+cmd+"{"+arg+"}");
  for(const [,symbol,suffix] of tex.matchAll(/(\\[a-z]+)(?:_\{?([a-zA-Z0-9]|\\[a-z]+)\}?)?/g)){
    if(!greek[symbol])continue;
    if(!suffix)remember(greek[symbol],symbol);
    else if(greek[suffix]||suffix.length===1)remember(greek[symbol]+(greek[suffix]||suffix),symbol+"_{"+suffix+"}");
  }
  for(const [,font,letter,number] of tex.matchAll(/\\(mathcal|mathbb|mathbf)\{([A-Z])\}\}?_\{?(\d+)\}?/g))
    remember(letter+number,"\\"+font+"{"+letter+"}_{"+number+"}");
  return found;
}

function restoreSymbols(text,tex){
  const names=aliases(tex);
  const keys=[...names.keys()].filter(k=>names.get(k)).sort((a,b)=>b.length-a.length);
  if(!keys.length || keys.length>128)return text;
  // Keys consist solely of letters, combining accents and digits.
  return text.replace(new RegExp(keys.join("|"),"gu"),(flat,i,s)=>{
    const before=s[i-1]||"",after=s.slice(i+flat.length,i+flat.length+8);
    if(/[α-ω0-9]/.test(before)||/^[α-ω0-9]/.test(after))return flat;
    const attachedLeft=/[a-zA-Z]/.test(before),attachedRight=/^[a-zA-Z]/.test(after);
    if(attachedLeft && !/^[α-ω]/.test(flat))return flat;
    if(attachedRight && !/^(?:is|are|and|or|in|of|to|for|with)\b/.test(after))return flat;
    return (attachedLeft?" ":"")+"\\("+names.get(flat)+"\\)"+(attachedRight?" ":"");
  });
}

// Formula.Read separates Paddle regions and display blocks by blank lines.
export function mixedMarkdown(text,joinLines,previews){
  const parts=text.replace(/\r\n?/g,"\n").split(/\n{2,}/);
  const math=parts.map(p=>p.startsWith("\\[")&&p.endsWith("\\]")?p.slice(2,-2).trim():"");
  return parts.map((part,i)=>{
    if(math[i] || /[\\$\x60]|^~~~/m.test(part))return part;
    if(joinLines)part=cleanLines(part);
    if(i===0)part=part.replace(/^(\d+(?:\.\d+){1,3}\.\s+[A-Z][^\n]{2,90}[\p{L}\d])(?=\n)/u,"### $1");
    const nearby=[math[i-1],math[i+1]].filter(s=>s&&!previews?.has(s));
    return nearby.length?restoreSymbols(part,nearby.join("\n")):part;
  }).join("\n\n");
}
