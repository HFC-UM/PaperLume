import {test} from "node:test";
import assert from "node:assert/strict";
import {paperMath} from "../web/math.js";
import {plan} from "../web/translate.js";
import {render} from "../web/render.js";
const conf={plugins:[],target:"zh",joinLines:true,mode:"paper"};
test("numbered matrices and constraints are centered and protected in distinct paragraphs",()=>{
  const raw="Let \\( A \\) be\n\\( A=\\begin{bmatrix}1&2\\\\3&4\\end{bmatrix} \\) (12a)\nThen\n\\( \\min_{x>1} f(x) \\tag{13} \\)";
  const source=paperMath(raw,true);
  const view=render(source);
  assert.equal(view.total,3);assert.equal(view.failed,0);
  assert.match(view.html,/<mtable/);
  assert.equal((view.html.match(/equation-no/g)||[]).length,2);
  assert.equal(paperMath(source,true),source);
  const work=plan(source,conf,[],"ocr");
  assert.equal(work.parts.filter(p=>p.prompt).length,2);
  for(const part of work.parts)if(part.prompt)assert.doesNotMatch(part.prompt,/bmatrix|tag\{|\\min|M[23]/);
  const result=work.finish(work.parts.map(p=>p.literal??p.lead+(p.body.includes("M1")?"取 [M1]":"则")+p.tail).join(""));
  assert.match(result,/\\tag\{12a\}/);assert.match(result,/\\tag\{13\}/);assert.equal(render(result).failed,0);
});
test("text references, code blocks and math-only images",()=>{
  const raw="See Eq. (3) and \\(a\\) (2) in the text.\n\n~~~js\n$e$ (2)\n~~~";
  assert.equal(paperMath(raw),raw);
  assert.match(paperMath("\\(x^2\\tag{14}\\)"),/\\\[/);
  const p=plan(paperMath("\\(a+b=c\\) (7)",true),conf,[],"ocr");
  assert.ok(p.parts.every(x=>"literal" in x));
  assert.match(p.finish(p.parts.map(x=>x.literal).join("")),/\\tag\{7\}/);
});
test("only repair a lone mismatched OCR equation with a trailing tag",()=>{
  const source="Let\n\\( A=\\begin{bmatrix}x\\\\y\\end{bmatrix}\\tag{4}\\]\nThen\n\\[ z\\in S \\tag{5}\\)";
  assert.equal(paperMath(source,false),source);
  const fixed=paperMath(source,true);
  const view=render(fixed);
  assert.equal(view.total,2);assert.equal(view.failed,0);
  assert.equal(view.html.match(/equation-no/g).length,2);
  assert.equal(paperMath(fixed,true),fixed);
  for(const s of ["\\( x\\]","~~~js\n\\( y \\tag{1}\\]\n~~~","\\(x\\) + \\(y\\tag{2}\\]"])
    assert.equal(paperMath(s,true),s);
});
test("detect missing, invented and duplicated math tokens per paragraph",()=>{
  const w=plan("Given $x$ and $y$.",conf,[]);
  const p=w.parts[0];
  assert.ok(p.valid("已知 [M2] 和 [M1]。"));
  for(const text of ["[M1]","[M2][M2]","[M3][M1]","[M1][M2][M3]"])assert.ok(!p.valid(text));
  assert.equal(w.finish(p.body),"Given $x$ and $y$.");
});
