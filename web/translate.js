import {replaceMath} from "./math.js";
export const prompts={
  paper:"请将以下论文片段翻译为{target}。保持术语准确、语气严谨，忠实保留数值、单位、文献编号和 Markdown 格式。只输出译文，不添加解释。\n\n{text}",
  concise:"将以下内容翻译为{target}，表达自然简洁，保留原有格式。只输出译文。\n\n{text}"
};
export const langs={auto:"中英互译",zh:"简体中文",en:"英语",tw:"繁体中文",ja:"日语",ko:"韩语",fr:"法语",de:"德语",es:"西班牙语",ru:"俄语",it:"意大利语",pt:"葡萄牙语"};
export function language(s){
  const c=(s.match(/[\u3400-\u9fff]/g)||[]).length;
  if(/[\u3040-\u30ff]/.test(s))return "ja";
  if(/[\uac00-\ud7af]/.test(s))return "ko";
  if(c>0 && c*5 >= (s.match(/[a-z]/gi)||[]).length)return "zh";
  if(/[а-я]/i.test(s))return "ru";
  return "en";
}
export function targetOf(text,pref){
  return pref==="auto"?(language(text)==="zh"?"en":"zh"):pref;
}
export function validatePlugins(data){
  const items=[],invalid=[...(data.invalid||[])],seen=new Set();
  for(const p of data.items){
    try{
      if(!p || typeof p.id!=="string" || !/^[a-z0-9][a-z0-9.-]{1,60}$/.test(p.id) || seen.has(p.id) || p.api!==1 ||
          typeof p.name!=="string" || !p.name.trim() || typeof p.version!=="string" || !p.version.trim() || (p.description!=null && typeof p.description!=="string") || (p.instruction!=null && (typeof p.instruction!=="string"||p.instruction.length>300)))throw Error();
      for(const stage of ["ocr","before","after","terms"]){
        if(p[stage]==null)continue;
        if(!Array.isArray(p[stage]) || p[stage].length>128 || p[stage].some(pair=>!Array.isArray(pair)||pair.length!==2||!pair[0]||pair.some(v=>typeof v!=="string"||v.length>160)))throw Error();
      }
      if(p.targets!=null && (!Array.isArray(p.targets)||p.targets.some(t=>typeof t!=="string"||t==="auto"||!Object.hasOwn(langs,t))))throw Error();
      if(p.sources!=null && (!Array.isArray(p.sources)||p.sources.some(t=>!["selection","ocr","manual"].includes(t))))throw Error();
      seen.add(p.id);items.push(p);
    }catch{invalid.push(typeof p?.id==="string"?p.id:"未知扩展");}
  }
  return {items,invalid};
}
function rules(s,plugins,stage){
  for(const p of plugins) for(const [key,value] of p[stage]||[]){
    if(!s.includes(key)) continue;
    if(s.length+(value.length-key.length)*(s.split(key).length-1)>80000)throw Error(p.name+" 处理后的文字过长");
    s=s.replaceAll(key,()=>value);
  }
  return s;
}
export function cleanLines(text) {
  if(/^\s{0,3}(\x60\x60\x60|~~~)/m.test(text))return text;
  return text.replace(/([a-zA-Z]{2,})-\n[ \t]*(?=[a-z])/g,"$1")
    .replace(/([\u3400-\u9fff])\n(?=[\u3400-\u9fff])/g,"$1")
    .replace(/^([^\s>#*|+\-].*?[a-zA-Z,])\n(?=[a-z])/gm,"$1 ");
}
function mask(text){
  let letter="M";
  while(text.includes("["+letter))letter+="M";
  const blocks=[],display=new Set();
  const masked=replaceMath(text,m=>{
    blocks.push(m.raw);
    const label="["+letter+blocks.length+"]";
    if(m.block)display.add(label);
    return label;
  });
  const token=new RegExp("\\["+letter+"(\\d+)\\]","g");
  function restore(str,final=true){
    const used=new Set();
    const result=str.replace(token,(_,n)=>{
      if(used.has(n)||!blocks[+n-1]||String(+n)!==n){if(final)throw Error("模型重复或改写了公式标记，请分段重试。");return _;}
      used.add(n);return blocks[+n-1];
    });
    if(final && used.size!==blocks.length)throw Error("模型漏掉了公式，已停止合并。请分段重试。");
    return result;
  }
  function chunks(s){
    const pieces=[];
    let start=0;
    // Display equations bypass the model entirely and stay between paragraphs.
    for(const match of s.matchAll(token)){
      if(!display.has(match[0]))continue;
      pieces.push(...splitText(s.slice(start,match.index)),match[0]);
      start=match.index+match[0].length;
    }
    pieces.push(...splitText(s.slice(start)));
    return pieces;
  }
  return {masked,restore,token,chunks};
}
// Keep the prompt and its response within a small local model's context.
export function splitText(text){
  let rest=text, chunks=[];
  while(rest.length){
    let w=0,end=0,line=0,stop=0,space=0;
    for(const c of rest){
      w+=c.charCodeAt(0)>127?3:1;
      if(w>1100)break;
      end+=c.length;
      if(c==="\n")line=end;
      if(/[。！？.!?；;]/.test(c))stop=end;
      if(/\s/.test(c))space=end;
    }
    if(end===rest.length){chunks.push(rest);break;}
    let cut=line||stop||space||end;
    if(/\[M+\d*$/.test(rest.slice(0,cut)))cut=rest.lastIndexOf("[",cut-1)||cut;
    chunks.push(rest.slice(0,cut));rest=rest.slice(cut);
  }
  return chunks;
}
export function plan(text,settings,available,source="manual"){
  if(!text.trim())throw Error("请先输入或选中原文。");
  if(text.length>40000)throw Error("一次最多翻译 4 万个字符，请分段处理。");
  const {masked,restore,token,chunks}=mask(text.replace(/\r\n?/g,"\n"));
  const target=targetOf(masked.replace(token,""),settings.target);
  const extensions=available.filter(p=>settings.plugins.includes(p.id)&&(!p.targets||p.targets.includes(target))&&(!p.sources||p.sources.includes(source)));
  let s=source==="ocr"?rules(masked,extensions,"ocr"):masked;
  if(settings.joinLines && source!=="manual")s=cleanLines(s);
  s=rules(s,extensions,"before");
  const parts=chunks(s).map(chunk=>{
    let body=chunk.trim();
    if(!body.replace(token,"").match(/[\p{L}\p{N}]/u))return {literal:chunk};
    const hints=[];
    for(const p of extensions){
      if(p.instruction)hints.push(p.instruction);
      for(const [a,b] of p.terms||[])if(body.includes(a))hints.push(a+" 译为 "+b);
    }
    const labels=body.match(token)||[];
    if(labels.length)hints.push("以下标记代表数学公式，译文中必须各保留一次："+labels.join(" ")+"。");
    if(hints.join("").length>420)throw Error("本段提示词过长，请少启用几个扩展。");
    const template=settings.mode==="custom"?settings.prompt:prompts[settings.mode]||prompts.paper;
    const prompt=template.replace(/\{(target|text)\}/g,(_,k)=>k==="target"?langs[target]:(hints.length?hints.join("\n")+"\n\n":"")+body);
    return {prompt,body,valid:answer=>{
      const returned=answer.match(token)||[];
      return labels.length===returned.length && labels.every(label=>returned.includes(label));
    },lead:chunk.match(/^\s*/)[0],tail:chunk.match(/\s*$/)[0]};
  });
  return {parts,target,restore,finish:answer=>restore(rules(answer,extensions,"after"))};
}
