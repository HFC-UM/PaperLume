import {compile} from "./compile.mjs";
import {tests} from "./ocrtest.mjs";
import fs from "node:fs";
import {execFileSync} from "node:child_process";
import path from "node:path";
fs.cpSync("plugins",tests+"/plugins",{recursive:true});
compile(["src/Settings.cs","src/Weights.cs","src/Hotkeys.cs","tests/NativeTest.cs"],"NativeTest",["/define:COMPONENT_TESTS"],true,tests);
for(const name of ["OcrTest","NativeTest"])
  execFileSync(path.resolve(tests,name+".exe"),{stdio:"inherit",windowsHide:true});
