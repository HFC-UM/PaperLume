// Keep Markdown code opaque. Match delimiters before Markdown consumes backslashes.
const environments = /^(?:equation\*?|align\*?|aligned|gather\*?|gathered|multline\*?|cases|[pbvBV]?matrix|array|split)$/;
function escaped(s, i) {
  let j = i;
  while (j > 0 && s[j - 1] === "\\") j--;
  return (i - j) % 2 === 1;
}
function matchAt(s, i, recover, repairOcr) {
  // Some vision decoders mix \( and \] on a single numbered display.
  // Limit repairs to a complete line with no other math delimiters.
  if(repairOcr && s[i]==="\\" && (s[i+1]==="(" || s[i+1]==="[") &&
      !s.slice(s.lastIndexOf("\n",i-1)+1,i).trim()){
    const nl=s.indexOf("\n",i);
    const line=s.slice(i,nl<0?s.length:nl).trimEnd();
    const tex=line.slice(2,-2).trim();
    if(line.endsWith(s[i+1]==="("?"\\]":"\\)") && !/\\[()[\]]/.test(tex) &&
       /\\tag\*?\s*\{\d+(?:\.\d+)?[a-z]?\}\s*$/i.test(tex)){
      return {raw:line,tex,block:false};
    }
  }
  // A host Markdown pass may remove the backslashes around \( ... \).
  // Only infer math inside brackets when a strong TeX signal remains.
  if (recover && (s[i]==="(" || s[i]==="[" || s[i]==="（")) {
    const close=s[i]==="["?"]":s[i]==="（"?"）":")";
    let depth=1;
    for (let j=i+1;j<s.length && j-i<2048 && s[j]!=="\n";j++) {
      if (s[j]===s[i]) depth++;
      if (s[j]!==close || --depth) continue;
      const tex=s.slice(i+1,j).trim();
      if (!/(?:[_^]\{[^{}]+\}|\\(?:frac|sqrt|sum|int|begin|alpha|beta|theta|sigma|pi|lambda|Delta|omega)\b|[a-zA-Z][_^]\w\s*[=<>])/.test(tex)) return;
      if (/[\u4e00-\u9fff]/.test(tex) && !tex.includes("\\text{")) return;
      return {tex,raw:s.slice(i,j+1),block:s[i]==="["};
    }
    return;
  }
  let open, close, block, env;
  if (s[i] === "\\") {
    if (s[i+1] === "(") { open = "\\("; close = "\\)"; }
    else if (s[i+1] === "[") { open = "\\["; close = "\\]"; block = true; }
    else if (s.startsWith("\\begin{", i)) {
      const name = /^\\begin\{([a-zA-Z*]+)\}/.exec(s.slice(i,i+25));
      if (!name || !environments.test(name[1])) return;
      open = name[0]; close = "\\end{" + name[1] + "}"; block = env = true;
    } else return;
  } else if (s[i] === "$") {
    block = s[i+1] === "$";
    open = close = block ? "$$" : "$";
    if (!block && (!s[i+1] || /\s/.test(s[i+1]))) return;
  } else return;
  const start = i + open.length;
  for (let j = start; j < s.length && j - start < 32768; j++) {
    if (!block && s[j] === "\n" && (open === "$" || s[j+1] === "\n")) return;
    if (!env && ((open==="\\(" && s.startsWith("\\]",j)) || (open==="\\[" && s.startsWith("\\)",j))) && !escaped(s,j)) return;
    if (!s.startsWith(close, j) || escaped(s,j)) continue;
    if (open === "$" && (/\s/.test(s[j-1]) || s[j+1] === "$" || /[0-9]/.test(s[j+1] || ""))) return;
    const end = j + close.length, raw = s.slice(i,end);
    const tex = env ? raw : s.slice(start,j).trim();
    if (tex) return {raw,tex,block:!!block};
    return;
  }
}
export function replaceMath(s, render, recover=false, repairOcr=false) {
  let last = 0, out = "";
  for (let i=0; i<s.length;) {
    const c = s[i];
    if (!(recover && "([（".includes(c)) && c !== "$" && c !== "\\" && c !== "\x60" && c !== "~") { i++; continue; }
    if (c === "\\" && s[i+1] === "\\") { i+=2;continue; }
    if (escaped(s,i)) { i++; continue; }
    if (c === "\x60" || c === "~") {
      let j=i+1;
      while (s[j] === c) j++;
      const mark = s.slice(i,j);
      if (mark.length >= 3 && /^ {0,3}$/.test(s.slice(s.lastIndexOf("\n",i-1)+1,i))) {
        const line = s.indexOf("\n",j);
        if (line < 0) break;
        const re = new RegExp("^ {0,3}" + c + "{" + mark.length + ",}[ \\t]*\\r?$","gm");
        re.lastIndex = line+1;
        if (!re.exec(s)) break;
        if (/^(math|latex|tex)$/i.test(s.slice(j,line).trim())) {
          const raw=s.slice(i,re.lastIndex);
          out += s.slice(last,i) + render({raw,tex:s.slice(line+1,re.lastIndex).split("\n").slice(0,-1).join("\n").trim(),block:true});
          last=re.lastIndex;
        }
        i=re.lastIndex; continue;
      }
      const end = c === "~" ? -1 : s.indexOf(mark,j);
      i = end < 0 ? j : end + mark.length; continue;
    }
    const m = matchAt(s,i,recover,repairOcr);
    if (!m) { i += s.startsWith("$$",i) ? 2 : 1; continue; }
    out += s.slice(last,i) + render(m);
    i += m.raw.length; last=i;
  }
  return out+s.slice(last);
}

// Preserve equation numbers as TeX so copying into another editor also works.
// Parse delimiters first: matrix row separators, currency and code stay opaque.
export function paperMath(input,ocr=false){
  const blocks=[];
  let prefix="PLFORM";
  while(input.includes(prefix))prefix+="X";
  const masked=replaceMath(input.replace(/\r\n?/g,"\n"),m=>{
    blocks.push(m);
    return prefix+(blocks.length-1)+"Z";
  },false,ocr);
  if(!blocks.length)return input;
  const key=prefix+"(\\d+)Z";
  const equation=new RegExp("^[ \\t]*"+key+"[ \\t]*(?:[（(](\\d{1,4}(?:\\.\\d+)?[a-z]?)[）)])?[ \\t]*$","gmi");
  const marked=masked.replace(equation,(line,idx,number)=>{
    const m=blocks[idx];
    if(!m)return line;
    const numbered=/\\tag\*?\s*\{/.test(m.tex);
    if(!number && (m.block || (!numbered && (!ocr || !/[=∈∑]|\\(?:sum|int|begin|in|frac)\b/.test(m.tex)))))return line;
    if(number && !numbered)m.tex+=" \\tag{"+number+"}";
    m.raw="\\[\n"+m.tex+"\n\\]";
    return "\n"+prefix+idx+"Z\n";
  });
  const compact=ocr?marked.replace(/[ \t]+([.,;:，。；：])/g,"$1").replace(/(\S) {2,}(?=\S)/g,"$1 "):marked;
  return (ocr?compact.replace(/\n{3,}/g,"\n\n").trim():compact)
    .replace(new RegExp(key,"g"),(v,idx)=>blocks[idx]?.raw??v);
}
