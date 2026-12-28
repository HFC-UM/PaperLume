import fs from "node:fs";
import {build} from "esbuild";
import {out,compile,stage} from "./scripts/compile.mjs";
import {icon} from "./scripts/icon.mjs";
const read=p=>fs.readFileSync(p,"utf8"),write=fs.writeFileSync,list=fs.readdirSync;
stage();
fs.copyFileSync("scripts/pix2tex_worker.py",out+"/pix2tex_worker.py");
const katex=read("node_modules/katex/dist/katex.min.css").replace(/src:url\((fonts\/[^)]+\.woff2)\)[^}]+/g,(_,p)=>
  'src:url(data:font/woff2;base64,'+fs.readFileSync("node_modules/katex/dist/"+p).toString("base64")+') format("woff2")');
const js=(await build({entryPoints:["web/app.js"],bundle:true,minify:true,write:false,charset:"utf8",legalComments:"none"})).outputFiles[0].text;
const html=read("web/index.html").replace("/*APP*/",()=>js.replace(/<\/script/gi,"<\\/script")).replace("/*STYLES*/",()=>katex+"\n"+read("web/styles.css"));
if(Buffer.byteLength(html)>1950000)throw Error("Page too large for WebView2 NavigateToString");
write("build/paper.html",html);
write("build/logo.ico",icon());
compile(list("src").filter(f=>f.endsWith(".cs")).map(f=>"src/"+f),"PaperLume",
  ["/resource:build/paper.html,paper.html","/win32icon:build/logo.ico","/win32manifest:src/app.manifest"]);
for(const folder of ["typography","signals","3DGS"])fs.cpSync("plugins/"+folder,out+"/plugins/"+folder,{recursive:true});
const notices=["katex","markdown-it","entities","mdurl","linkify-it","uc.micro","punycode.js"].map(dep=>{
  const dir="node_modules/"+dep;
  return dep+"\n"+read(dir+"/"+list(dir).find(n=>n.startsWith("LICENSE")));
}).join("\n\n");
const dlls=list("build/notices").filter(n=>n!=="microsoft.ml.onnxruntime.managed-ThirdPartyNotices.txt").map(f=>f+"\n"+read("build/notices/"+f)).join("\n\n");
write(out+"/ThirdParty.txt",notices+"\n\n"+dlls+"\n\nPaddlePaddle PP-OCRv6 small models and dictionary (unmodified)\nhttps://github.com/PaddlePaddle/PaddleOCR\nhttps://huggingface.co/PaddlePaddle/PP-OCRv6_small_det_onnx\nhttps://huggingface.co/PaddlePaddle/PP-OCRv6_small_rec_onnx\n"+read("docs/PaddleOCR-LICENSE.txt"));
console.log("Built "+out+"/PaperLume.exe");
