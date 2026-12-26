import fs from "node:fs";
import path from "node:path";
import {execFileSync} from "node:child_process";
const sdk=process.env.WINDIR+"/Microsoft.NET/Framework64/v4.0.30319/";
export const out="dist/PaperLume";
export function compile(files,name,extra=[],test=false,folder=out){
  const args=["/nologo","/platform:x64","/optimize+","/unsafe","/codepage:65001","/target:"+(test?"exe":"winexe"),"/out:"+folder+"/"+name+".exe",
    ...["System.Net.Http","System.Web.Extensions","System.Security","System.IO.Compression","System.Drawing","System.Windows.Forms"].map(n=>"/r:"+n+".dll"),
    ...["netstandard"].map(n=>"/r:"+sdk+n+".dll"),
    ...fs.readdirSync("build/lib").filter(f=>/^(System|Microsoft)\..*dll$/.test(f)).map(f=>"/r:build/lib/"+f),
    ...extra,...files.map(f=>path.normalize(f))];
  execFileSync(sdk+"csc.exe",args,{stdio:"inherit"});
}
export function stage(folder=out){
  for(const name of ["latexocr","mineru"])fs.mkdirSync(path.join(folder,"weights",name),{recursive:true});
  fs.cpSync("build/lib",folder,{recursive:true});
  fs.cpSync("build/models",folder+"/models",{recursive:true});
}
