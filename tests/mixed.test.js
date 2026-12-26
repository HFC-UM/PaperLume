import {test} from "node:test";
import assert from "node:assert/strict";
import {mixedMarkdown} from "../web/mixed.js";
import {render} from "../web/render.js";
import {paperMath,replaceMath} from "../web/math.js";
import {plan} from "../web/translate.js";

const eq=String.raw`\begin{gathered}{{\mathcal{E}=f(\hat{x})}}\\ {{\quad+\frac{\beta_{k}}{m}\sum_{i=1}^{m}x_i+\frac{\gamma}{n}\sum_{j=1}^{n} y_j}}\end{gathered} \tag{7}`;
const block="\\[\n"+eq+"\n\\]";
test("two-row display has the same fractions, sums and label after a Markdown round trip",()=>{
  const raw="2.1. Estimation\nWe mea-\nsure x̂.\n\n"+block+"\n\nHere βk and γ are weights.";
  const src=paperMath(mixedMarkdown(raw,true),true);
  assert.match(src,/^### 2\.1\. Estimation\nWe measure/);
  assert.ok(src.includes("\\(\\hat{x}\\)")&&src.includes("\\(\\beta_{k}\\)")&&src.includes("\\(\\gamma\\)"));
  const w=plan(src,{plugins:[],target:"zh",joinLines:true,mode:"paper"},[],"ocr");
  const output=w.finish(w.parts.map(p=>p.literal??p.lead+p.body.replace("We measure","测量")+p.tail).join(""));
  for(const s of [src,output]){
    assert.ok(s.includes(block));
    const view=render(s);
    assert.equal(view.failed,0);assert.equal(view.total,4);
    assert.equal(view.html.match(/<mfrac>/g).length,2);
    assert.equal(view.html.match(/<munderover>/g).length,2);
    assert.match(view.html,/equation-no">\(7\)/);assert.doesNotMatch(view.html,/class="fallback"/);
    assert.equal(replaceMath(s,m=>m.raw),s);
  }
});
test("OCR wrapping respects settings and only restores supported references in nearby prose",()=>{
  const input="Cost C2 follows.\nExperi-\nment.\n\n"+block+"\n\nA price is $5, βk follows.";
  assert.equal(mixedMarkdown(input,false),input);
  const text=mixedMarkdown(input,true);
  assert.match(text,/Experiment\./);assert.ok(text.includes("Cost C2")&&text.includes("$5, βk"));
  const body="\\mathcal{P}_{8}+\\mathbf{P}_{8}";
  const ambiguous="Here P8 is defined.\n\n\\[\n"+body+"\n\\]";
  assert.equal(mixedMarkdown(ambiguous,true),ambiguous);
});
test("if both OCR passes fail, use only the associated local crop and keep code editable",()=>{
  const bad=String.raw`\begin{array}{c}x\\{{\phantom{\quad +\sum_i y_i}}\end{array} \tag{9}`;
  const raw="\\[\n"+bad+"\n\\]";
  assert.equal(render(raw).failed,1);
  const checked=render(raw,false,new Map([[bad,"iVBORw0KGgo="]]));
  assert.equal(checked.failed,0);
  assert.match(checked.html,/class="formula-preview"/);assert.match(checked.html,/equation-no">\(9\)/);
  assert.ok(!checked.html.includes("\\phantom"));
  assert.doesNotMatch(render(raw,false,new Map([[bad,'x" onerror="test']])).html,/<img/);
  assert.doesNotMatch(render(raw,false,new Map([[eq,'dummy']])).html,/<img/);
  assert.equal(render(block,false,new Map([[bad,"abc"]])).failed,0);
});
