import fs from "node:fs";
import {spawn} from "node:child_process";
import {createInterface} from "node:readline";
import {once} from "node:events";
import assert from "node:assert/strict";
import {compile,stage,out} from "./compile.mjs";
import {plan} from "../web/translate.js";
import {render} from "../web/render.js";

const run="build/check";
stage(run);
compile(["tests/LocalAI.cs","src/Engine.cs","src/LocalServer.cs","src/Settings.cs","src/Weights.cs","src/Ocr.cs"],"LocalAI",[],true,run);
const config=out+"/local.json";
fs.writeFileSync(run+"/local.json",fs.existsSync(config)?fs.readFileSync(config):"{}");
const defaults={target:"auto",mode:"paper",plugins:[],joinLines:true};
const processAI=spawn(run+"/LocalAI.exe",[],{stdio:["pipe","pipe","inherit"],windowsHide:true});
const exit=once(processAI,"exit");
const lines=createInterface({input:processAI.stdout})[Symbol.asyncIterator]();
async function read(){
  const line=await lines.next();
  if(line.done)throw Error("Local integration test ended early.");
  return JSON.parse(line.value);
}
try{
  const {ocr}=await read();
  assert.match(ocr,/500\s*Hz/);
  console.log("PP-OCRv6:",ocr);
  const sample="The variance of the sample mean is $\\sigma^2/N$ for $N$ independent measurements.";
  for(const [s,kind] of [[ocr,"ocr"],[sample,"selection"]]){
    const work=plan(s,defaults,[],kind);
    assert.equal(work.parts.length,1);
    processAI.stdin.write(JSON.stringify(work.parts[0].prompt)+"\n");
    const {answer,ms}=await read();
    const result=work.finish(answer);
    console.log(kind,ms+" ms",result);
    assert.match(result,/[\u4e00-\u9fff]/);
    if(kind==="ocr")assert.match(result,/500\s*(Hz|赫兹)/i);
    else {const output=render(result);assert.equal(output.total,2);assert.equal(output.failed,0);}
  }
}finally{
  processAI.stdin.end();
  const [code]=await exit;assert.equal(code,0);
}
