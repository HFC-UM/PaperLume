import {test} from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import {render} from "../web/render.js";
import {replaceMath} from "../web/math.js";
import {plan,validatePlugins,splitText,cleanLines,targetOf} from "../web/translate.js";
const defaults={target:"auto",mode:"paper",plugins:[],joinLines:true};
const data=JSON.parse(fs.readFileSync("plugins/signals/plugin.json","utf8"));
test("inline math, fractions, fenced math, aligned equations and matrices",()=>{
  const input=["$a_i$","\\(f_0=1\\)","\\[\\frac{\\sigma}{\\sqrt{N}}\\]","$$A^TB$$",
    "\\begin{pmatrix}1&0\\\\2&3\\end{pmatrix}","\\begin{align}x&=2\\\\y&=1\\end{align}","\x60\x60\x60math\nx^2\n\x60\x60\x60"].join("\n");
  const view=render(input);
  assert.equal(view.total,7);assert.equal(view.failed,0);
  for(const tag of ["mfrac","msqrt","mtable","msub"])assert.ok(view.html.includes("<"+tag));
});
test("Markdown structure survives and code, currency, escapes and unfinished formulas remain literal",()=>{
  const view=render("**Results**\n\n| x | value |\n|---|---|\n| $x_1$ | 2 |\n\n\x60$b$\x60\n\n~~~python\n$a$\n~~~\n$5 and $10, \\$20; \\(x");
  assert.equal(view.total,1);assert.match(view.html,/<strong>Results<\/strong>/);assert.match(view.html,/<table>/);
  assert.match(view.html,/<code>\$b\$<\/code>/);
});
test("HTML and external resources are not loaded and unsupported math falls back",()=>{
  const view=render("<img src=x onerror=alert(1)> ![a](https://example.org) $\\unknownSymbol$ $\\href{https://example.org}{x}$");
  assert.doesNotMatch(view.html,/<img|<script|<a\s/i);assert.ok(view.failed);assert.ok(view.html.includes("unknownSymbol"));
});
test("auto target ignores math commands and short bilingual content",()=>{
  assert.equal(targetOf("计算","auto"),"en");assert.equal(targetOf("Context","auto"),"zh");
  assert.equal(plan("方差 $\\operatorname{Var}(\\overline{X})$",defaults,[]).target,"en");
  assert.equal(targetOf("test","de"),"de");
});
test("formula markers do not collide with existing references or send TeX to the model",()=>{
  const formula="\\(\\bar{x}_{k,i}=0\\)";
  const p=plan("See [M1], "+formula+" and $\\pi$.",defaults,[]);
  assert.match(p.parts[0].prompt,/\[MM1\]/);assert.ok(!p.parts[0].prompt.includes("\\bar"));
  assert.equal(p.finish("见 [M1]，[MM1] 和 [MM2]。"),"见 [M1]，"+formula+" 和 $\\pi$。");
  assert.throws(()=>p.finish("[MM1]"),/漏掉/);
  assert.throws(()=>p.finish("[MM1][MM1]"),/重复/);
  assert.throws(()=>p.finish("[MM01][MM2]"),/改写/);
  assert.equal(p.restore("见 [MM1]",false),"见 "+formula);
});
test("math-only passages bypass AI, long inputs respect the split limit",()=>{
  const p=plan("$$a+b=c$$",defaults,[]);
  assert.equal(p.finish(p.parts[0].literal),"$$a+b=c$$");
  const text="x".repeat(1097)+"[M123]abc\n"+"论文段落。".repeat(1100)+"🦋";
  const out=splitText(text);
  assert.ok(out.some(t=>t.includes("[M123]")));assert.equal(out.join(""),text);
  assert.ok(out.every(t=>t.length<=1100));assert.throws(()=>plan("y".repeat(40001),defaults,[]));
});
test("custom prompts and line restoration",()=>{
  assert.equal(cleanLines("experi-\nmental"),"experimental");
  assert.equal(cleanLines("测量\n结果"),"测量结果");
  const p=plan("A stable\nsignal",{...defaults,mode:"custom",prompt:"To {target} -> {text}"},[],"selection");
  assert.equal(p.parts[0].prompt,"To 简体中文 -> A stable signal");
  assert.ok(plan("A stable\nsignal",defaults,[]).parts[0].prompt.includes("stable\nsignal"));
});
test("plugin discovery rejects malformed, incompatible and duplicate entries",()=>{
  const p=validatePlugins({items:[data,{...data},{...data,id:"wrong",api:2},{...data,id:"a-b",before:[["","x"]]},null]});
  assert.equal(p.items.length,1);assert.equal(p.invalid.length,4);
});
test("only enabled plugins and matching terms apply",()=>{
  const s="The sampling rate is fixed.";
  assert.doesNotMatch(plan(s,defaults,[data]).parts[0].prompt,/采样率/);
  const conf={...defaults,plugins:[data.id]};
  const work=plan(s,conf,[data]);
  assert.match(work.parts[0].prompt,/采样率/);assert.doesNotMatch(work.parts[0].prompt,/波束成形/);
  assert.doesNotMatch(plan(s,{...conf,target:"ja"},[data]).parts[0].prompt,/采样率/);
});
test("OCR and output rules are scoped to the source and preserve protected formulas",()=>{
  const p={...data,sources:["ocr"],ocr:[["lO Hz","10 Hz"]],before:[["Hz","Hertz"]],after:[["赫兹","Hz"]]};
  const conf={...defaults,plugins:[p.id]};
  const work=plan("lO Hz $Hz$",conf,[p],"ocr");
  assert.match(work.parts[0].prompt,/10 Hertz \[M1\]/);assert.equal(work.finish("10 赫兹 [M1]"),"10 Hz $Hz$");
  assert.match(plan("lO Hz",conf,[p],"selection").parts[0].prompt,/lO Hz/);
});
test("manifest examples pass actual parser",()=>{
  const files=fs.readdirSync("plugins").map(d=>JSON.parse(fs.readFileSync("plugins/"+d+"/plugin.json","utf8")));
  assert.deepEqual(validatePlugins({items:files}).invalid,[]);
});
test("offline fonts, local resources and source IDs",()=>{
  const html=fs.readFileSync("build/paper.html","utf8");
  assert.match(html,/data:font\/woff2/);assert.doesNotMatch(html,/url\(fonts\/|<script src=/);
  const page=fs.readFileSync("web/index.html","utf8"),code=fs.readFileSync("web/app.js","utf8");
  const ids=Array.from(page.matchAll(/ id="([^"]+)"/g),m=>m[1]);
  assert.equal(new Set(ids).size,ids.length);
  for(const [,id] of code.matchAll(/\$\("([^"]+)"\)/g))assert.ok(ids.includes(id),id);
  assert.doesNotMatch(code,/UAV|无人机|Manggo/);
});
test("Glossary limits are independent of replacement limits",()=>{
  const terms=Array.from({length:1024},(_,i)=>["term"+i,"词"+i]);
  const p={...data,terms};
  assert.equal(validatePlugins({items:[p]}).items.length,1);
  assert.equal(validatePlugins({items:[{...p,terms:[...terms,terms[0]]}]}).items.length,0);
  assert.equal(validatePlugins({items:[{...p,after:terms.slice(0,129)}]}).items.length,0);
  const text=terms.map(([k])=>k).join(" ");
  const result=plan(text,{...defaults,target:"zh",plugins:[p.id],mode:"custom",prompt:"{text}"},[p]);
  assert.ok(result.parts.every(x=>x.prompt.length-x.body.length<=420));
  assert.match(plan("term1023",{...defaults,target:"zh",plugins:[p.id]},[p]).parts[0].prompt,/term1023 译为 词1023/);
});
test("3DGS uses full terms, word boundaries and standalone shorter occurrences",()=>{
  const p=JSON.parse(fs.readFileSync("plugins/3DGS/plugin.json","utf8"));
  const conf={...defaults,plugins:[p.id],target:"zh"};
  for(const source of ["manual","selection","ocr"]){
    const {prompt}=plan("3D Gaussian Splatting (3DGS) in an array.",conf,[p],source).parts[0];
    assert.match(prompt,/3D Gaussian Splatting \(3DGS\) 译为 三维高斯泼溅/);
    assert.doesNotMatch(prompt,/3DGS 译为|ray 译为|Gaussian Splatting 译为/);
  }
  const {prompt}=plan("3D Gaussian Splatting (3DGS) and 3DGS, 3DGS.",conf,[p,p]).parts[0];
  assert.equal(prompt.match(/3DGS 译为/g).length,1);
});
test("Dense terms leave room for protected formulas",()=>{
  const p={...data,terms:Array.from({length:80},(_,i)=>["word"+i,"术语"+i])};
  const text="$x$ "+p.terms.map(([k])=>k).join(" ");
  const result=plan(text,{...defaults,plugins:[p.id],mode:"custom",prompt:"{text}"},[p]);
  const {prompt,body}=result.parts[0];
  assert.ok(prompt.length-body.length<=420);
  assert.match(prompt,/公式.*\[M1\]/);
  assert.match(prompt,/译为/);
  assert.equal(result.restore(body),text);
});
