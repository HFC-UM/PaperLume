import {compile,stage} from "./compile.mjs";
export const tests="build/check";
stage(tests);
compile(["src/Ocr.cs","src/FormulaLayout.cs","src/Formula.cs","src/Vision.cs","src/Weights.cs",
  "src/Engine.cs","src/LocalServer.cs","src/Settings.cs","tests/OcrTest.cs"],"OcrTest",[],true,tests);
