import fs from "node:fs";
import {build} from "esbuild";
const read=p=>fs.readFileSync(p,"utf8");
const katex=read("node_modules/katex/dist/katex.min.css").replace(/src:url\((fonts\/[^)]+\.woff2)\)[^}]+/g,(_,p)=>
  'src:url(data:font/woff2;base64,'+fs.readFileSync("node_modules/katex/dist/"+p).toString("base64")+') format("woff2")');
const js=(await build({entryPoints:["web/app.js"],bundle:true,minify:true,write:false,target:"safari16",legalComments:"inline"})).outputFiles[0].text;
const css='#localBtn,[data-tab="ocrTab"],#loadModel,#unload{display:none!important}';
const html=read("web/index.html").replace("/*STYLES*/",()=>katex+read("web/styles.css")+css)
  .replace("/*APP*/",()=>read("linux/bridge.js")+"\n"+js.replace(/<\/script/gi,"<\\/script"));
fs.mkdirSync("build",{recursive:true});
fs.writeFileSync("build/linux.html",html);

