import fs from "node:fs";
import {zipSync,unzipSync} from "fflate";
import {createHash} from "node:crypto";
import assert from "node:assert/strict";
import {out} from "./compile.mjs";
const version=JSON.parse(fs.readFileSync("package.json","utf8")).version;
const sha=buf=>createHash("sha256").update(buf).digest("hex");
const bin="PaperLume-v"+version+"-windows-x64.zip";
const source="PaperLume-v"+version+"-source.zip";
const docs=["docs/images/paper.png","docs/images/model.png","docs/images/ocr.png","weights/latexocr/README.md","weights/mineru/README.md","README.md","docs/USAGE.md","docs/PLUGINS.md","docs/PaddleOCR-LICENSE.txt","LICENSE"];
const bundled=["plugins/3DGS/plugin.json","plugins/typography/plugin.json","plugins/signals/plugin.json"];
const libs=["Microsoft.ML.OnnxRuntime","Microsoft.Web.WebView2.Core","Microsoft.Web.WebView2.WinForms",
  "onnxruntime","onnxruntime_providers_shared","System.Buffers","System.Memory","System.Numerics.Vectors",
  "System.Runtime.CompilerServices.Unsafe","WebView2Loader"].map(x=>x+".dll");
const binaries=["PaperLume.exe","pix2tex_worker.py","ThirdParty.txt",...libs,"models/PP-OCRv6_small_det.onnx",
  "models/PP-OCRv6_small_rec.onnx","models/ppocrv6_dict.txt"];
const src=["linux/api.py","linux/paperlume.py","linux/test_api.py","linux/bridge.js","linux/build.mjs","linux/README.md",...docs,...bundled,".gitignore","package.json","package-lock.json","build.mjs",
  "scripts/pix2tex_worker.py",...["scripts","src","web","tests"].flatMap(d=>fs.readdirSync(d).filter(f=>/\.(?:cs|js|mjs|css|html|manifest|ps1)$/.test(f)).map(f=>d+"/"+f))];
const checks=[];
function pack(name,root,paths){
  const entries={};
  for(const relative of paths.sort()){
    assert.ok(!/(^|\/)(local\.json|\.env|node_modules|build\/|dist\/)/i.test(relative));
    const path=root+relative;
    assert.ok(fs.lstatSync(path).isFile(),"Expected a regular file "+path);
    const buf=fs.readFileSync(path);
    if(!/\.(?:onnx|dll|exe|png)$/.test(relative)){
      assert.doesNotMatch(buf.toString("utf8"),/[DE]:[\\/](?:LLM|Codexplace|pot)[\\/]|Users[\\/]\d{4,}[\\/]|sk-[a-zA-Z0-9_-]{25,}/i);
    }
    entries["PaperLume/"+relative]=buf;
  }
  const zip=zipSync(entries,{level:6});
  const decoded=unzipSync(zip);
  assert.equal(Object.keys(decoded).length,paths.length);
  for(const p of Object.keys(entries))assert.equal(sha(decoded[p]),sha(entries[p]),p);
  fs.writeFileSync("dist/"+name,zip);
  checks.push(sha(zip)+"  "+name);
  console.log(name,paths.length+" files,",(zip.length/1048576).toFixed(2)+" MiB compressed,",
    (Object.values(entries).reduce((sum,b)=>sum+b.length,0)/1048576).toFixed(2)+" MiB unpacked.");
}
for(const f of docs){
  fs.mkdirSync(out+"/"+f.slice(0,f.lastIndexOf("/")+1),{recursive:true});fs.copyFileSync(f,out+"/"+f);
}
for(const f of bundled)fs.copyFileSync(f,out+"/"+f);
pack(bin,out+"/",[...binaries,...docs,...bundled]);
pack(source,"",src);
await import("../linux/build.mjs");
const preview="dist/linux-preview/";
const files=["linux/api.py","linux/paperlume.py","linux/test_api.py","linux/README.md","LICENSE",...bundled];
for(const f of files){
  fs.mkdirSync(preview+f.slice(0,f.lastIndexOf("/")+1),{recursive:true});
  fs.copyFileSync(f,preview+f);
}
fs.copyFileSync("build/linux.html",preview+"linux/linux.html");
fs.copyFileSync(out+"/ThirdParty.txt",preview+"ThirdParty.txt");
pack("PaperLume-v"+version+"-linux-preview.zip",preview,[...files,"linux/linux.html","ThirdParty.txt"]);
fs.writeFileSync("dist/SHA256SUMS.txt",checks.join("\n")+"\n");
