using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PaperLume {
    sealed class ScanResult {
        public string Text,Label,Warning;
        public System.Collections.Generic.Dictionary<string,string> Previews;
        public ScanResult(string text,string label,string warning=""){Text=text;Label=label;Warning=warning;}
    }
    sealed class Scanner : IDisposable {
        readonly Lazy<Ocr> paddle=new Lazy<Ocr>(()=>new Ocr());
        readonly Vision vision=new Vision();
        public readonly Formula Latex;
        public Scanner(string root){Latex=new Formula(root);}
        static bool LooksLikeMath(string text){
            return Regex.IsMatch(text,@"[∑∫∏∇√∈∉∅∂∥≈≤≥∀∃∞⊤∝]|[=<>±×]\s*[\p{L}\d(]|\([0-9]{1,3}\)\s*(?:\n|$)") ||
                   Regex.Matches(text,@"[α-ωΑ-Ω=<>^_{}]").Count>=3;
        }
        public async Task<ScanResult> Read(Bitmap img,Settings s,Engine engine,Action<string> progress,CancellationToken token){
            if((long)img.Width*img.Height>24000000)throw new InvalidOperationException("图片过大，请直接框选一栏或一段。");
            if(s.ocrMode=="multimodal"){
                progress("大模型 · 文字与公式");
                return new ScanResult(await engine.Recognize(s,img,token),"大模型图文");
            }
            bool auto=s.ocrMode=="auto";
            string quick=null;
            if(auto || s.ocrMode=="paddle"){
                progress("PaddleOCR");
                quick=paddle.Value.Read(img,token);
                if(!auto || (quick!="" && !LooksLikeMath(quick)))return new ScanResult(quick,"PaddleOCR");
            }
            var mode=auto?(Vision.Available(s)?"paper":Latex.Available?"mixed":"paddle"):s.ocrMode;
            try{
                if(mode=="paper"){
                    if(!Vision.Available(s))throw new InvalidOperationException("请在「识别」中选择图文模型、投影文件和 llama-server.exe。");
                    string label=s.visionSource=="library"?"MinerU Flash":"MinerU";
                    progress(label+" · 论文图文");
                    var text=await vision.Read(img,s,token,Math.Min(2.0,Math.Max(1.0,1250d/Math.Max(img.Width,img.Height))));
                    return new ScanResult(text,label);
                }
                if(mode=="mixed" || mode=="formula"){
                    if(!Latex.Available)throw new InvalidOperationException("请先在「识别」中安装 LaTeX-OCR 权重。");
                    bool single=mode=="formula";
                    string label=single?"LaTeX-OCR":"Paddle + LaTeX-OCR";
                    progress(label);
                    var previews=new System.Collections.Generic.Dictionary<string,string>();
                    var result=await Latex.Read(img,paddle.Value,single,token,previews);
                    return new ScanResult(result,label){Previews=previews};
                }
                return new ScanResult(quick,"PaddleOCR","检测到公式。可在「识别」里安装 LaTeX-OCR 或配置图文模型。");
            }catch(OperationCanceledException){throw;}
            catch(Exception){
                token.ThrowIfCancellationRequested();
                if(!auto || String.IsNullOrWhiteSpace(quick))throw;
                return new ScanResult(quick,"PaddleOCR","公式识别未成功，已改用普通文字识别。请核对公式或在设置中选择识别模式。");
            }
        }
        public void Release(){vision.Release();Latex.Release();}
        public void Dispose(){vision.Dispose();Latex.Dispose();if(paddle.IsValueCreated)paddle.Value.Dispose();}
    }
}
