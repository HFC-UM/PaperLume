import {defaults,actions,shortcut,duplicate} from "./shortcuts.js";
import {render} from "./render.js";
import {paperMath} from "./math.js";
import {mixedMarkdown} from "./mixed.js";
import {langs,plan,prompts,language,validatePlugins} from "./translate.js";
import {setIcon} from "./icons.js";
const $=id=>document.getElementById(id);
const all=query=>Array.from(document.querySelectorAll(query));
const host=window.paperHost??window.chrome?.webview;
const send=(type,fields={})=>host?.postMessage({type,...fields});
const exampleEn="**Signal averaging.** For $N$ independent samples with variance $\\sigma^2$, the standard deviation of the mean is\n\n\\[\\operatorname{SD}(\\bar{x})=\\frac{\\sigma}{\\sqrt{N}}\\]";
const exampleZh="**信号平均。** 若 $N$ 个样本相互独立，且方差均为 $\\sigma^2$，则样本均值的标准差为\n\n\\[\\operatorname{SD}(\\bar{x})=\\frac{\\sigma}{\\sqrt{N}}\\]";
const themes={
  松墨:["#fffefa","#303533","#173f37","#136d5b"],
  杏笺:["#f9f1df","#433728","#543c26","#995025"],
  雾蓝:["#f0f5fa","#303f56","#17345a","#315c9c"],
  夜读:["#1d242a","#d1d7de","#e9f4f0","#86d7be"]
};
let weights={},flashBusy=false;
let prefs,plugins=[],bad=[],apiProfiles=[],installed=false,installing=false,profile="local",paths={},warming=false;
const leaf=p=>p.split(/[\\/]/).pop();
function modelTitle(){
  return prefs.provider==="local"?(prefs.modelFile?leaf(prefs.modelFile).replace(/\.gguf$/i,""):prefs.localName):prefs.model;
}
let formulaPreviews=null;
let original="",translation="",source="manual",editing=false,raw=false,busy=false;
let active,sequence=0,version=0,timer,frame,selected=new Set(),custom="";
for(const item of all("[data-icon]"))setIcon(item,item.dataset.icon);
for(const [id,name] of Object.entries(langs))$("target").add(new Option(name,id));
function notify(text,long=false){
  if($("prefs").open){$("dialogNote").textContent=text;$("dialogNote").hidden=false;return;}
  clearTimeout(timer);$("notice").textContent=text;$("notice").hidden=false;
  timer=setTimeout(()=>$("notice").hidden=true,long?6500:2500);
}
// Match numbered equations across the two columns using their measured baselines.
// Small overflows can fit without a scrollbar. Long expressions remain scrollable.
let reflow=0,synced=false;
const articles=[$("original"),$("result")];
function scheduleLayout(){
  if(reflow)return;
  reflow=requestAnimationFrame(()=>{
    reflow=0;
    const formulas=all("article .katex-display"),pairs=articles.map(a=>Array.from(a.querySelectorAll(".equation")));
    for(const f of formulas)f.style.removeProperty("font-size");
    for(const e of pairs.flat())e.style.removeProperty("--offset");
    const scales=formulas.map(f=>{
      const width=f.clientWidth;
      return width>0 && f.scrollWidth>width+1 ? Math.max(.82,(width-3)/f.scrollWidth) : 1;
    });
    formulas.forEach((f,i)=>{if(scales[i]<1)f.style.fontSize=scales[i]+"em";});
    const [left,right]=pairs;
    synced=!busy&&!editing&&!raw&&$("pages").classList.contains("split")&&left.length>0&&left.length===right.length&&
      left.every((el,i)=>el.lastElementChild.textContent===right[i].lastElementChild.textContent);
    if(!synced)return;
    const y=(el,column)=>el.lastElementChild.getBoundingClientRect().top+articles[column].scrollTop;
    const differences=left.map((el,i)=>y(el,0)-y(right[i],1));
    let shifted=0;
    differences.forEach((value,i)=>{
      const delta=value-shifted;
      if(Math.abs(delta)>1){
        (delta>0?right:left)[i].style.setProperty("--offset",Math.abs(delta)+"px");
        shifted+=delta;
      }
    });
  });
}
const observe=new ResizeObserver(scheduleLayout);
const pending=new WeakMap();
for(const a of articles){
  observe.observe(a);
  a.addEventListener("scroll",()=>{
    if(!synced)return;
    if(pending.get(a)===a.scrollTop){pending.delete(a);return;}
    pending.delete(a);
    const other=a===articles[0]?articles[1]:articles[0];
    if(other.scrollTop!==a.scrollTop){
      other.scrollTop=a.scrollTop;
      pending.set(other,other.scrollTop);
    }
  },{passive:true});
}
document.fonts.ready.then(scheduleLayout);
document.fonts.addEventListener("loadingdone",scheduleLayout);
function appearance(settings){
  const style=document.documentElement.style;
  for(const name of ["paper","ink","translation","accent"])style.setProperty("--"+name,settings[name]);
  const [r,g,b]=settings.accent.slice(1).match(/../g).map(x=>parseInt(x,16));
  style.setProperty("--on",.299*r+.587*g+.114*b>155?"#142a26":"#ffffff");
  style.setProperty("--source-size",settings.sourceSize+"px");style.setProperty("--result-size",settings.resultSize+"px");
  $("srcPt").textContent=settings.sourceSize;$("dstPt").textContent=settings.resultSize;
  $("pages").classList.toggle("split",settings.sideBySide);scheduleLayout();
}
function status(message){
  $("status").textContent=message||(warming?"加载本地模型…":modelTitle());
  $("model").classList.toggle("busy",busy);
}
function keyHint(title,key){return key?title+" · "+key:title;}
function translateHint(){return prefs.translateKey?"按 "+prefs.translateKey+" 翻译":"点击翻译按钮";}
function apply(){
  appearance(prefs);$("target").value=prefs.target;
  $("capture").title=keyHint("截图翻译",prefs.capture);
  $("edit").title=keyHint(editing?"预览原文":"编辑原文",prefs.editKey);
  $("translate").title=keyHint("翻译或停止",prefs.translateKey);
  $("new").title=keyHint("清空并输入",prefs.newKey);
  $("image").title=keyHint("打开图片",prefs.imageKey);
  $("settings").title=keyHint("偏好设置",prefs.settingsKey);
  $("input").placeholder="在这里输入或粘贴论文片段，"+translateHint()+"…";
  $("model").title=keyHint(modelTitle(),prefs.selection?prefs.selection+" 划词翻译":"");
  if(!busy)status();
}
function setBusy(state,message){
  busy=state;scheduleLayout();
  $("translate").firstElementChild.textContent=busy?"停止":"翻译";
  setIcon($("translate").lastElementChild,busy?"stop":"arrow");
  status(message);
}
function paint(id,text,code=false){
  if(id==="result")$(id).classList.toggle("code",code);
  if(code)$(id).textContent=text;
  else $(id).innerHTML=render(text,false,formulaPreviews).html;
  scheduleLayout();
}
function result(value,hint=""){
  translation=value;
  $("result").classList.toggle("idle",!value);
  $("copyResult").disabled=!value;$("raw").disabled=!value;
  if(!value)$("result").textContent=hint||"译文将显示在这里";
  else paint("result",value,raw);
}
function setRaw(value){
  raw=value;$("raw").classList.toggle("active",raw);
  if(translation)result(translation);
}
function editor(enabled,focus=true){
  editing=enabled;
  $("input").hidden=!enabled;$("original").hidden=enabled;
  $("edit").classList.toggle("active",enabled);
  $("edit").title=keyHint(enabled?"预览原文":"编辑原文",prefs.editKey);setIcon($("edit"),enabled?"check":"edit");
  if(enabled && focus)$("input").focus();
  if(!enabled){
    original=paperMath($("input").value);
    $("input").value=original;
    $("original").lang=language(original);
    paint("original",original);
    $("original").scrollTop=0;
  }
}
function setSource(text,kind,previews=null){
  formulaPreviews=previews;
  source=kind;original=text;$("input").value=text;
  $("origin").textContent=({selection:"划词",ocr:"PaddleOCR",manual:"输入",sample:"示例"})[kind];
  $("copySource").disabled=!text;editor(!text);setRaw(false);
}
function cancel(notifyHost=true){
  version++;
  if(frame)cancelAnimationFrame(frame);frame=0;
  if(active){active.reject(new Error("cancel"));active=null;}
  if(notifyHost)send("cancel");
  if(busy){setBusy(false);if(!translation)result("","已停止");}
}
function sample(stop=true){
  cancel(stop);setSource(exampleEn,"sample");result(exampleZh);$("result").scrollTop=0;
}
function chat(prompt,onText){
  if(!host)throw Error("请从纸译桌面程序启动翻译。");
  return new Promise((resolve,reject)=>{
    const id=String(++sequence);active={id,resolve,reject,onText};
    send("chat",{id,text:prompt});
  });
}
async function translate(){
  if(editing)editor(false);
  if(!original.trim()){editor(true);return;}
  cancel();
  const job=version;
  setRaw(false);result("","正在翻译…");$("result").scrollTop=0;
  try{
    const work=plan(original,prefs,plugins,source==="sample"?"manual":source);
    let full="",i=0,fallback=0;
    const total=work.parts.filter(p=>p.prompt).length;
    for(const part of work.parts){
      if(job!==version)return;
      if("literal" in part){full+=part.literal;continue;}
      i++;
      setBusy(true,"翻译中 · "+langs[work.target]+(total>1?"  "+i+"/"+total:""));
      let partial="",painted=0;
      const final=await chat(part.prompt,delta=>{
        partial+=delta;
        if(!frame && (partial===delta || performance.now()-painted>Math.min(210,36+full.length/75)))frame=requestAnimationFrame(()=>{
          frame=0;
          if(job===version && busy){
            result(work.restore(full+part.lead+partial,false));
            painted=performance.now();
          }
        });
      });
      if(frame)cancelAnimationFrame(frame);frame=0;
      if(job!==version)return;
      let answer=final.trim();
      if(!part.valid(answer)){
        // Never substitute incorrect math. Keep the unmatched paragraph in its source language.
        fallback++;answer=part.body;
      }
      full+=part.lead+answer+part.tail;
    }
    result(work.finish(full));setBusy(false);
    if(fallback)notify("模型改写了公式标记，已为 "+fallback+" 段保留原文。可编辑原文后重试。",true);
  }catch(e){
    if(job!==version)return;
    if(frame)cancelAnimationFrame(frame);frame=0;
    result("",e.message);setBusy(false);
  }
}
function newText(text,kind,previews=null){
  cancel();
  if(text.length>40000){notify("选区超过 4 万字符，请分段翻译。",true);return;}
  if($("prefs").open)closePrefs();
  if(kind==="ocr" && previews)text=mixedMarkdown(text,prefs.joinLines,previews);
  setSource(paperMath(text,kind==="ocr"),kind,previews);translate();
}
function quick(){
  appearance(prefs);
  send("quick",{sourceSize:prefs.sourceSize,resultSize:prefs.resultSize,target:prefs.target});
}
$("translate").onclick=()=>busy?cancel():translate();
$("titlebar").onmousedown=e=>{
  if(e.button!==0 || e.target.closest("button"))return;
  if(e.detail===2)send("expand");else send("move");
};
for(const action of ["pin","min","hide","capture","paste","quit"])$(action).onclick=()=>send(action);
$("exit").onclick=()=>send("quit");
$("image").onclick=()=>send("pick",{id:"image"});
$("copySource").onclick=()=>send("copy",{text:$("input").value});
$("copyResult").onclick=()=>send("copy",{text:translation});
$("raw").onclick=()=>setRaw(!raw);
$("new").onclick=()=>{cancel();setSource("","manual");result("");};
$("edit").onclick=()=>{cancel();editor(!editing);};
$("original").ondblclick=()=>$("edit").click();
$("input").oninput=()=>{
  if(busy)cancel();
  source="manual";$("origin").textContent="输入";$("copySource").disabled=!$("input").value;
  result("",translateHint());
};
$("target").onchange=()=>{
  prefs.target=$("target").value;quick();
  if($("input").value.trim())translate();
};
for(const btn of all("[data-step]"))btn.onclick=()=>{
  const key=btn.closest("#source")?"sourceSize":"resultSize";
  prefs[key]=Math.max(12,Math.min(36,prefs[key]+Number(btn.dataset.step)));quick();
};
document.addEventListener("paste",e=>{
  if($("prefs").open)return;
  const text=e.clipboardData.getData("text/plain");
  if(!text && Array.from(e.clipboardData.items).some(i=>i.type.startsWith("image/"))){
    e.preventDefault();send("paste");return;
  }
  if(!editing){
    if(text){e.preventDefault();newText(text,"manual");}
  }
});
document.addEventListener("keydown",e=>{
  if($("prefs").open)return;
  if(e.key==="Escape"){
    if(busy)cancel();else if(editing&&$("input").value)editor(false);else send("hide");
  }else if(prefs){
    const combo=shortcut(e);
    const field=combo && Object.keys(actions).find(id=>prefs[id]===combo);
    if(field){e.preventDefault();if(!e.repeat)$(actions[field]).click();}
  }
});

function tab(id){
  for(const b of all("[data-tab]")){
    const show=b.dataset.tab===id;
    b.classList.toggle("active",show);$(b.dataset.tab).hidden=!show;
  }
  $("panes").scrollTop=0;$("dialogNote").hidden=true;
}
for(const btn of all("[data-tab]"))btn.onclick=()=>tab(btn.dataset.tab);
function listPlugins(){
  const el=$("pluginList");el.replaceChildren();
  for(const p of plugins){
    const row=document.createElement("label"),box=document.createElement("input"),details=document.createElement("span");
    row.className="check";box.type="checkbox";box.checked=selected.has(p.id);
    box.onchange=()=>box.checked?selected.add(p.id):selected.delete(p.id);
    const name=document.createElement("b"),info=document.createElement("small");
    name.textContent=p.name+"  ·  "+p.version;info.textContent=p.description||p.id;
    details.append(name,info);row.append(box,details);el.append(row);
  }
  if(!plugins.length)el.textContent="还没有可用扩展。";
  if(bad.length){const msg=document.createElement("small");msg.textContent="未加载或 ID 重复："+bad.join("、");el.append(msg);}
}
const colors=["paper","ink","translationColor","accent"];
function look(){
  const settings={paper:$("paper").value,ink:$("ink").value,translation:$("translationColor").value,accent:$("accent").value,
    sourceSize:Number($("sourceSize").value),resultSize:Number($("resultSize").value),sideBySide:$("sideBySide").checked};
  $("srcShow").textContent=settings.sourceSize+" px";$("dstShow").textContent=settings.resultSize+" px";
  appearance(settings);return settings;
}
function preset(){
  const mode=$("mode").value;
  $("prompt").readOnly=mode!=="custom";
  $("prompt").value=mode==="custom"?custom:prompts[mode];
}
$("mode").onchange=preset;
$("prompt").oninput=()=>custom=$("prompt").value;
for(const id of [...colors,"sourceSize","resultSize","sideBySide"])$(id).oninput=look;
for(const [name,values] of Object.entries(themes)){
  const b=document.createElement("button");b.textContent=name;b.style.background=values[0];b.style.color=values[1];
  b.onclick=()=>{colors.forEach((id,i)=>$(id).value=values[i]);look();};$("themes").append(b);
}
function selectProfile(id){
  if(id==="local" && $("ocrMode").value==="multimodal"){
    $("ocrMode").value="auto";$("ocrMode").onchange();
  }
  profile=id;
  $("localBtn").classList.toggle("active",id==="local");$("apiBtn").classList.toggle("active",id==="api");
  $("localPane").hidden=id!=="local";$("apiPane").hidden=id!=="api";
}
$("localBtn").onclick=()=>selectProfile("local");
$("apiBtn").onclick=()=>selectProfile("api");
for(const el of all("[data-path]")){
  const {path,label}=el.dataset;
  const key=document.createElement("span"),file=document.createElement("button"),clear=document.createElement("button");
  key.textContent=label;
  file.className="filename";file.onclick=()=>send("pick",{id:path});
  clear.className="clearPath";clear.title="清除"+label;setIcon(clear,"close");
  clear.onclick=()=>{paths[path]="";showPaths();};
  el.append(key,file,clear);
}
function showPaths(){
  const runner=$("runner").value;
  const shared=runner==="shared",llama=runner==="llama";
  for(const el of all("[data-path]")){
    const id=el.dataset.path,file=paths[id],button=el.querySelector(".filename");
    const hint=llama && id==="modelFile"?"选择要直接加载的 .gguf":el.dataset.empty;
    button.textContent=file?leaf(file):hint;
    button.classList.toggle("empty",!file);
    button.title=file||hint;
    el.querySelector(".clearPath").hidden=!file;
  }
  $("managed").hidden=shared;$("nameRow").hidden=llama||(!shared&&!!paths.modelFile);
  $("storeRow").hidden=runner!=="ollama";
  $("runHint").textContent=shared?"连接已运行的 Ollama。退出时请求卸载所用模型，保留服务。":
    llama?"直接读取 GGUF，退出纸译时关闭专属进程。":
    "导入会创建独立模型名，可能额外占用磁盘。已有模型可直接填名称。";
  $("loadModel").textContent=!shared&&paths.modelFile&&!llama?"导入并启用":"保存并加载";
  const library=$("visionSource").value==="library";
  $("weightPath").textContent=$("weightPath").title=weights.path||"weights";
  $("visionManual").hidden=library;
  $("visionLibrary").hidden=!library;
  $("installFlash").textContent=flashBusy?"停止下载":weights.flash?"校验文件":"下载轻量版";
  $("flashFiles").title=[weights.main,weights.projector].filter(Boolean).join("\n");
  if(!flashBusy)$("flashStatus").textContent=weights.flash?"已下载 · 513 MiB":"约 513 MiB · 支持续传";
  $("visionState").textContent=flashBusy?"处理中":library?(weights.flash?(paths.visionExe?"Flash 0.8B":"待选程序"):"未下载"):
    paths.visionFile&&paths.visionExe&&paths.visionProjector?"自选模型":"可选";
  $("latexState").textContent=installing?"正在安装":installed?"已安装":"可选";
  $("install").textContent=installing?"取消安装":installed?"校验并修复":"安装组件与权重";
  $("ocrHint").textContent=({
    auto:"优先使用 PaddleOCR。检测到公式时，依次选用已配置的论文图文、分区识别或快速文字。",
    multimodal:"截图、打开或粘贴的图片会发送至当前 API。模型需支持图片输入。HTTP 会明文传输图片，仅在可信网络使用。",
    paddle:"速度优先，适用于不含复杂公式的正文。",
    paper:"整栏识别文字与公式，保留行内数学符号和编号。冷启动需要几秒钟。",
    mixed:"PaddleOCR 读取正文，LaTeX-OCR 读取居中或带编号的独立公式。行内公式仍按文本识别。",
    formula:"只框选一条公式，直接显示 LaTeX 排版，不调用翻译模型。"
  })[$("ocrMode").value];
}
$("openWeights").onclick=()=>send("weights");
$("visionSource").onchange=()=>{showPaths();send("checkWeights");};
$("installFlash").onclick=()=>{
  if(flashBusy){send("stopFlash");return;}
  flashBusy=true;showPaths();$("flashStatus").textContent="准备校验权重…";send("installFlash");
};
$("runner").onchange=()=>{
  const kind=$("runner").value;
  if(kind!=="shared" && paths.runnerExe && /llama-server\.exe$/i.test(paths.runnerExe)!==(kind==="llama"))paths.runnerExe="";
  if(!paths.runnerExe && kind===prefs.runner)paths.runnerExe=prefs.runnerExe;
  showPaths();
};
$("thinking").onchange=()=>{$("effortRow").hidden=$("thinking").value!=="on";};
$("imageInput").onchange=()=>{
  $("ocrMode").value=$("imageInput").checked?"multimodal":prefs.ocrMode==="multimodal"?"auto":prefs.ocrMode;
  $("ocrMode").onchange();
};
$("ocrMode").onchange=()=>{
  $("imageInput").checked=$("ocrMode").value==="multimodal";
  $("latexBox").open=installing||["mixed","formula"].includes($("ocrMode").value);
  $("visionBox").open=flashBusy||$("ocrMode").value==="paper";
  showPaths();
};
function installState(running,phase,error=""){
  installing=running;
  const hint={environment:"准备独立环境…",packages:"安装推理依赖，可能需要几分钟…",
    "weights.pth":"下载或校验识别权重…","image_resizer.pth":"下载或校验缩放权重…",loading:"正在进行加载测试…"};
  $("installNote").textContent=error||(running?hint[phase]||"准备安装…":"权重和环境已通过检查");
  showPaths();
}
$("install").onclick=()=>{
  if(installing){send("stopInstall");return;}
  if(!paths.pythonExe){notify("请先选择 64 位 Python 3.10 至 3.12 的 python.exe。");return;}
  installState(true,"");send("install",{text:paths.pythonExe,folder:paths.weightsDir});
};
let listId=0;
function resetList(){
  ++listId;
  $("fetchModels").disabled=false;
  $("modelList").replaceChildren();
  $("modelList").hidden=true;
  $("modelsHint").textContent="填写地址和密钥后获取模型，也可手动输入。";
}
function profilesFrom(m){
  apiProfiles=m.profiles||[];
  const vendor=$("apiVendor");
  vendor.querySelector("[data-saved]")?.remove();
  const group=document.createElement("optgroup");
  group.dataset.saved="1";group.label="已保存的自定义接口";
  for(const p of apiProfiles){
    if(!Array.from(vendor.options).some(o=>o.value===p.endpoint))
      group.append(new Option(p.endpoint,p.endpoint));
  }
  if(group.children.length)vendor.append(group);
}
function restoreApi(){
  const url=$("endpoint").value.trim().replace(/\/+$/,"");
  const p=apiProfiles.find(x=>x.endpoint===url);
  $("secret").value="";
  $("secret").disabled=false;
  $("clearKey").checked=false;
  $("clearRow").hidden=!p?.hasKey;
  $("secret").placeholder=p?.hasKey?"已保存 · 留空沿用，输入新密钥替换":"请输入此地址的密钥";
  $("modelName").value=p?.model||"";
}
$("clearKey").onchange=()=>{
  $("secret").disabled=$("clearKey").checked;
  if($("clearKey").checked)$("secret").value="";
};
function matchVendor(){
  const url=$("endpoint").value.trim().replace(/\/+$/,"");
  $("kimiHint").hidden=url!=="https://api.kimi.com/coding/v1";
  $("apiVendor").value=Array.from($("apiVendor").options).some(o=>o.value===url)?url:"";
}
$("apiVendor").onchange=()=>{
  $("endpoint").value=$("apiVendor").value;
  $("endpoint").dispatchEvent(new Event("input"));
  if(!$("endpoint").value)$("endpoint").focus();
};
$("endpoint").addEventListener("input",()=>{
  matchVendor();
  restoreApi();
});
for(const id of ["endpoint","secret","clearKey"])$(id).addEventListener("input",resetList);
$("fetchModels").onclick=()=>{
  $("fetchModels").disabled=true;
  $("modelsHint").textContent="正在查询…";
  send("models",{id:String(++listId),text:$("endpoint").value.trim(),key:$("secret").value,clearKey:$("clearKey").checked});
};
$("modelList").onchange=()=>{
  $("modelName").value=$("modelList").value;
  resetProbe();
};
let probeId=0;
function resetProbe(){
  ++probeId;
  $("testApi").disabled=false;
  $("apiStatus").textContent="发送一次简短请求，可能消耗额度。";
}
for(const field of ["endpoint","modelName","secret","clearKey","thinking","effort","stream"])$(field).addEventListener("input",resetProbe);
$("testApi").onclick=()=>{
  $("testApi").disabled=true;
  $("apiStatus").textContent="正在请求模型…";
  send("probe",{id:String(++probeId),key:$("secret").value,clearKey:$("clearKey").checked,
    prefs:{provider:"api",endpoint:$("endpoint").value.trim(),model:$("modelName").value.trim(),thinking:$("thinking").value,effort:$("effort").value,stream:$("stream").checked}});
};
function openPrefs(id="modelTab"){
  resetProbe();
  selected=new Set(prefs.plugins);listPlugins();
  $("endpoint").value=prefs.endpoint;matchVendor();resetList();$("modelName").value=prefs.model;$("mode").value=prefs.mode;
  $("runner").value=prefs.runner;$("localName").value=prefs.localName;
  $("thinking").value=prefs.thinking;$("thinking").onchange();
  $("effort").value=prefs.effort;
  $("imageInput").checked=prefs.ocrMode==="multimodal";
  $("ocrMode").value=prefs.ocrMode;
  $("visionSource").value=prefs.visionSource||"files";
  send("checkWeights");
  paths=Object.fromEntries(all("[data-path]").map(el=>[el.dataset.path,prefs[el.dataset.path]||""]));
  $("latexBox").open=installing||["mixed","formula"].includes(prefs.ocrMode);
  $("visionBox").open=flashBusy||prefs.ocrMode==="paper";
  selectProfile(prefs.provider);showPaths();
  restoreApi();$("modelName").value=prefs.model;
  custom=prefs.prompt||prompts.paper;preset();
  for(const id of ["warmup","joinLines","stream","sideBySide"])$(id).checked=prefs[id];
  for(const key of ["paper","ink","accent","sourceSize","resultSize","selection","toggle"])$(key).value=prefs[key];
  $("keyError").hidden=true;
  for(const id of Object.keys(actions))$(id).value=prefs[id]??defaults[id];
  $("translationColor").value=prefs.translation;$("shot").value=prefs.capture;
  look();tab(id);$("prefs").showModal();
}
function closePrefs(){resetList();$("secret").value="";$("prefs").close();apply();}
$("prefs").oncancel=e=>{e.preventDefault();closePrefs();};
$("settings").onclick=()=>openPrefs("lookTab");$("model").onclick=()=>openPrefs();
$("cancel").onclick=$("dismiss").onclick=closePrefs;
$("example").onclick=()=>{closePrefs();sample();};
$("openFolder").onclick=()=>send("folder");$("reload").onclick=()=>send("plugins");
const keyFields=Object.keys(defaults);
function keyError(text){
  $("keyError").textContent=text;$("keyError").hidden=!text;
}
function validateKeys(){
  const conflict=duplicate(keyFields.map(id=>$(id).value));
  keyError(conflict?conflict+" 已分配给多个操作，请换一个按键。":"");
  return !conflict;
}
function recordKey(field,value){
  field.value=value;
  validateKeys();
}
for(const id of keyFields){
  const field=$(id);
  field.placeholder="未设置";
  field.onfocus=()=>send("record",{text:"on"});
  field.onblur=()=>send("record",{text:"off"});
  field.onkeydown=e=>{
    if(e.key==="Tab" || e.key==="Escape")return;
    e.preventDefault();
    if(e.repeat || ["Control","Alt","Shift","Meta"].includes(e.key))return;
    if(e.key==="Backspace" || e.key==="Delete")return recordKey(field,"");
    const value=shortcut(e);
    if(value)recordKey(field,value);
    else keyError("不支持此按键，请换一个组合。");
  };
}
$("resetKeys").onclick=()=>{
  for(const id of keyFields)$(id).value=defaults[id];
  keyError("");
};
function save(load=false){
  if(!validateKeys()){tab("keysTab");$("keyError").scrollIntoView({block:"nearest"});return;}
  const {weightsDir,...selectedPaths}=paths;
  const mode=$("ocrMode").value;
  if(mode!==prefs.ocrMode && (mode==="formula"||mode==="mixed") && !installed){
    tab("ocrTab");$("latexBox").open=true;notify("请先安装 LaTeX-OCR，或选择其他识别模式。");return;
  }
  const visionSource=$("visionSource").value;
  if(mode==="paper" && visionSource==="library" && !weights.flash){
    tab("ocrTab");$("visionBox").open=true;notify("请先下载轻量版，或切换为自行指定模型。");return;
  }
  if(mode==="paper" && (!paths.visionExe || (visionSource==="files" && !(paths.visionFile&&paths.visionProjector)))){
    tab("ocrTab");$("visionBox").open=true;notify("请选择启动程序和对应的图文权重。");return;
  }
  const runner=$("runner").value;
  if(runner==="shared"){selectedPaths.modelFile="";selectedPaths.runnerExe="";}
  const bindings=Object.fromEntries(Object.keys(actions).map(id=>[id,$(id).value]));
  const next={...prefs,...bindings,...look(),...selectedPaths,provider:profile,runner,visionSource,ocrMode:$("ocrMode").value,localName:$("localName").value.trim(),
    endpoint:$("endpoint").value.trim(),model:$("modelName").value.trim(),
    selection:$("selection").value,capture:$("shot").value,toggle:$("toggle").value,mode:$("mode").value,prompt:custom,
    warmup:$("warmup").checked,thinking:$("thinking").value,effort:$("effort").value,stream:$("stream").checked,joinLines:$("joinLines").checked,plugins:[...selected]};
  const changed=["runner","runnerExe","modelFile","modelStore","localName","provider"].some(k=>prefs[k]!==next[k]);
  send("save",{prefs:next,key:$("secret").value,clearKey:$("clearKey").checked,load:profile==="local"&&(load||changed)});
}
$("save").onclick=()=>save();
$("loadModel").onclick=()=>save(true);
$("unload").onclick=()=>send("unload");
$("layout").onclick=()=>send("save",{prefs:{...prefs,sideBySide:!prefs.sideBySide}});
function receive(m){
  if(m.type==="init"||m.type==="plugins"){
    ({items:plugins,invalid:bad}=validatePlugins(m.plugins));
    if(m.type==="plugins"){listPlugins();if($("prefs").open)notify("已刷新扩展");return;}
  }
  switch(m.type){
    case "init":prefs=m.prefs;weights=m.weights||{};installed=m.installed;profilesFrom(m);apply();sample(false);if(m.warning)notify(m.warning,true);break;
    case "notice":notify(m.text,true);break;
    case "warming":warming=m.value;if(!busy)status(m.importing?"导入并加载模型…":null);break;
    case "stopped":cancel(false);warming=false;status();break;
    case "picked":
      paths[m.id]=m.text;
      if(m.id==="runnerExe")$("runner").value=/llama-server\.exe$/i.test(m.text)?"llama":"ollama";
      showPaths();break;
    case "weightState":weights=m.weights;installed=m.installed;if($("prefs").open)showPaths();break;
    case "flashProgress":$("flashStatus").textContent=m.text;break;
    case "flashDone":
      weights=m.weights;flashBusy=false;showPaths();
      $("flashStatus").textContent=m.error||"两个文件均已校验";
      notify(m.error||"MinerU Flash 权重已就绪。保存设置后生效。",true);
      break;
    case "installing":installState(true,m.phase);break;
    case "installed":installed=m.installed;installState(false,"",m.error);
      if(!m.error){$("latexBox").open=true;notify("LaTeX-OCR 已通过加载测试。可选择单条公式或分区识别。",true);}
      else if(!$("prefs").open)notify(m.error,true);
      break;
    case "settings":openPrefs();break;
    case "pin":$("pin").classList.toggle("active",m.value);break;
    case "models":{
      if(m.id!==String(listId))break;
      $("fetchModels").disabled=false;
      $("modelsHint").textContent=m.text;
      const list=$("modelList");
      list.replaceChildren(new Option("请选择模型",""),...m.models.map(id=>new Option(id,id)));
      list.hidden=!m.models.length;
      if(m.models.includes($("modelName").value))list.value=$("modelName").value;
      break;
    }
    case "probe":
      if(m.id===String(probeId)){
        $("testApi").disabled=false;
        $("apiStatus").textContent=m.text;
      }
      break;
    case "saved":prefs=m.prefs;profilesFrom(m);closePrefs();notify(m.loading?"设置已保存，正在准备本地模型…":"设置已保存");break;
    case "keyError":tab("keysTab");keyError(m.text);$("keyError").scrollIntoView({block:"nearest"});break;
    case "record":if(keyFields.includes(document.activeElement.id))recordKey(document.activeElement,m.text);break;
    case "selfSelection":{
      const el=$("input");
      const selection=editing?el.value.slice(el.selectionStart,el.selectionEnd):window.getSelection().toString();
      if(selection.trim())newText(selection,"selection");else notify("请先选中文字。");
      break;
    }
    case "source":newText(m.text,m.source,m.previews?new Map(Object.entries(m.previews)):null);
      if(m.label)$("origin").textContent=m.label;
      if(m.warning)notify(m.warning,true);
      break;
    case "scanning":cancel(false);setBusy(true,"正在识别…");result("","正在识别图片…");break;
    case "recognizing":if(busy){status(m.text);result("","正在用 "+m.text+" 识别图片…");}break;
    case "scanError":cancel(false);notify(m.text,true);break;
    case "delta":if(active?.id===m.id)active.onText(m.text);break;
    case "done":case "error":
      if(active?.id===m.id){
        const current=active;active=null;
        if(m.type==="done")current.resolve(m.text);else current.reject(Error(m.text));
      }
  }
}
if(host){
  host.addEventListener("message",e=>receive(e.data));send("ready");
}

