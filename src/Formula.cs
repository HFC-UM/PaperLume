using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PaperLume {
    sealed class Formula : IDisposable {
        readonly string root,python,script;
        readonly object sync=new object();
        readonly SemaphoreSlim gate=new SemaphoreSlim(1);
        readonly Timer idle;
        bool disposed;
        Child worker,installer;
        public Formula(string path){
            root=path;python=Path.Combine(root,"env","Scripts","python.exe");
            script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pix2tex_worker.py");
            idle=new Timer(_=>Release(),null,-1,-1);
        }
        public bool Available {get{
            return File.Exists(script) && File.Exists(python) && File.Exists(Path.Combine(root,"ready")) &&
                File.Exists(Path.Combine(Weights.Latex,"weights.pth")) && File.Exists(Path.Combine(Weights.Latex,"image_resizer.pth"));
        }}
        internal int Pid {get{return worker==null?0:worker.Proc.Id;}}
        Child Start(string exe,string command,string from){
            var args="-I -X utf8 "+Child.Quote(script)+" "+command+" "+Child.Quote(root);
            if(from!="")args+=" "+Child.Quote(from);
            var info=Child.StartInfo(Child.Check(exe,"python.exe"),args);
            info.WorkingDirectory=Path.GetDirectoryName(script);
            info.RedirectStandardInput=info.RedirectStandardOutput=info.RedirectStandardError=true;
            info.StandardOutputEncoding=Encoding.UTF8;
            var child=new Child(info);
            child.Proc.ErrorDataReceived+=(sender,e)=>{};
            child.Proc.BeginErrorReadLine();
            return child;
        }
        public async Task Install(string exe,string from,Action<string> progress,CancellationToken token){
            if(from!="" && (from.Contains("\"") || !Directory.Exists(from)))throw new InvalidOperationException("请重新选择权重文件夹。");
            if(!await gate.WaitAsync(0))throw new InvalidOperationException("请等待当前识别任务结束。");
            try{
                lock(sync){
                    if(disposed)throw new OperationCanceledException();
                    Release();
                    installer=Start(exe,"install",from==""?"":Path.GetFullPath(from).Replace('\\','/'));
                }
                var current=installer;
                string stage="environment";
                using(token.Register(()=>current.Dispose())){
                    var output=current.Proc.StandardOutput;
                    string line;
                    while((line=await output.ReadLineAsync())!=null){
                        token.ThrowIfCancellationRequested();
                        stage=line;progress(stage);
                    }
                    token.ThrowIfCancellationRequested();
                    if(!current.Proc.WaitForExit(3000)||current.Proc.ExitCode!=0 || !Available){
                        throw new InvalidOperationException(stage=="environment"?"请使用 64 位 Python 3.10 至 3.12，检查目录写入权限。":
                            stage=="packages"?"依赖安装失败，请检查 PyPI 网络和剩余空间。":
                            stage=="loading"?"模型未通过加载测试，请检查 Python 和 PyTorch 版本。":
                            "权重下载或校验失败。可选择包含官方两个 .pth 文件的文件夹重试。");
                    }
                }
            }finally{
                lock(sync){if(installer!=null)installer.Dispose();installer=null;}
                gate.Release();
            }
        }
        async Task<string[]> Predict(List<string> images,CancellationToken token){
            if(!Available)throw new InvalidOperationException("请在设置的「识别」中安装 LaTeX-OCR。");
            await gate.WaitAsync(token);
            try{
                Child current;
                lock(sync){
                    if(disposed)throw new OperationCanceledException();
                    idle.Change(-1,-1);
                    if(worker==null||worker.Proc.HasExited){Release();worker=Start(python,"read","");}
                    current=worker;
                }
                using(token.Register(()=>current.Dispose())){
                    var output=current.Proc.StandardOutput;
                    var serializer=new JavaScriptSerializer{MaxJsonLength=24000000};
                    await current.Proc.StandardInput.WriteLineAsync(serializer.Serialize(images));
                    await current.Proc.StandardInput.FlushAsync();
                    var line=await output.ReadLineAsync();
                    token.ThrowIfCancellationRequested();
                    var answers=String.IsNullOrWhiteSpace(line)?null:Json.Parse<string[]>(line);
                    if(answers==null || answers.Length!=images.Count)
                        throw new InvalidOperationException("LaTeX-OCR 未能读清公式。请重新框选公式或使用论文图文模式。");
                    return answers;
                }
            }catch{Release();throw;}
            finally{
                lock(sync){if(!disposed && worker!=null)idle.Change(90000,-1);}
                gate.Release();
            }
        }
        static bool Unusable(string tex){
            return String.IsNullOrWhiteSpace(tex) || tex.Length>4000 || Regex.IsMatch(tex,@"(\\[A-Za-z]{2,})\1{8,}");
        }
        internal static bool NeedsRetry(string tex){
            if(Unusable(tex))return true;
            // A phantom containing a real operator can make an entire row invisible.
            if(Regex.IsMatch(tex,@"\\(?:h|v)?phantom\s*\{(?:\\q?quad|~|\s|\\ )*(?:[+=-]|\\(?:sum|frac|int)\b)"))return true;
            int braces=0;
            for(int i=0;i<tex.Length;i++){
                if(tex[i]=='\\'){i++;continue;}
                if(tex[i]=='{')braces++;
                if(tex[i]=='}' && --braces<0)return true;
            }
            if(braces!=0)return true;
            var stack=new Stack<string>();
            foreach(Match match in Regex.Matches(tex,@"\\(begin|end)\s*\{([a-zA-Z*]+)\}")){
                var name=match.Groups[2].Value;
                if(match.Groups[1].Value=="begin")stack.Push(name);
                else if(stack.Count==0 || stack.Pop()!=name)return true;
            }
            return stack.Count!=0;
        }
        static double Scale(Region part,bool retry){
            double compact=Math.Max(1,Math.Min(1.65,94d/part.Box.Height));
            double detail=Math.Min(2,Math.Max(1,256d/part.Box.Height));
            double scale=part.MultiLine?detail:compact;
            if(retry)scale=part.MultiLine?compact:detail;
            return Math.Min(scale,Math.Min(1500d/part.Box.Width,1024d/part.Box.Height));
        }
        async Task<string[]> Recognize(Bitmap image,Region[] regions,CancellationToken token){
            var images=new List<string>();
            foreach(var region in regions){
                token.ThrowIfCancellationRequested();
                images.Add(Vision.Encode(image,region.Box,Scale(region,false)));
            }
            var predictions=await Predict(images,token);
            images.Clear();
            var retry=new List<int>();
            for(int i=0;i<regions.Length;i++){
                if(!NeedsRetry(predictions[i]) || Scale(regions[i],true)==Scale(regions[i],false))continue;
                token.ThrowIfCancellationRequested();
                retry.Add(i);
                images.Add(Vision.Encode(image,regions[i].Box,Scale(regions[i],true)));
            }
            if(retry.Count!=0){
                var alternatives=await Predict(images,token);
                for(int j=0;j<retry.Count;j++){
                    var index=retry[j];
                    string alt=alternatives[j];
                    if(NeedsRetry(alt))continue;
                    if(!Unusable(predictions[index]) && predictions[index].Contains(@"\\") && !alt.Contains(@"\\"))continue;
                    predictions[index]=alt;
                }
            }
            if(predictions.Any(Unusable))throw new InvalidOperationException("LaTeX-OCR 未能读清公式，请放大后重新框选。");
            return predictions;
        }
        internal static string Display(string tex,string number){
            tex=tex.Trim().Trim('$').Trim();
            if(tex.Length>=4 && ((tex.StartsWith(@"\[") && tex.EndsWith(@"\]")) || (tex.StartsWith(@"\(") && tex.EndsWith(@"\)"))))
                tex=tex.Substring(2,tex.Length-4).Trim();
            // pix2tex uses a centered one-column table for long equations. Use
            // display math in each row while leaving true matrices/tables alone.
            const string start=@"\begin{array}{c}",end=@"\end{array}";
            if(tex.StartsWith(start) && tex.EndsWith(end) && tex.Contains(@"\\") &&
                !tex.Contains("&") && tex.IndexOf(@"\begin{",start.Length,StringComparison.Ordinal)<0){
                tex=@"\begin{gathered}"+tex.Substring(start.Length,tex.Length-start.Length-end.Length)+@"\end{gathered}";
            }
            if(number!="" && !Regex.IsMatch(tex,@"\\tag\*?\s*\{"))tex+=@" \tag{"+number+"}";
            return tex;
        }
        public async Task<string> Read(Bitmap image,Ocr ocr,bool single,CancellationToken token,Dictionary<string,string> previews=null){
            var parts=FormulaLayout.Analyze(image,ocr,single,token);
            var regions=parts.Where(p=>p.Math).ToArray();
            if(regions.Length>16)throw new InvalidOperationException("每次最多识别 16 个公式，请缩小框选范围。");
            foreach(var part in parts.Where(p=>!p.Math)){
                token.ThrowIfCancellationRequested();
                using(var crop=image.Clone(part.Box,System.Drawing.Imaging.PixelFormat.Format24bppRgb))part.Text=ocr.Read(crop,token);
            }
            if(regions.Length!=0){
                var predictions=await Recognize(image,regions,token);
                int i=0;
                foreach(var part in regions){
                    string tex=Display(predictions[i++],part.Number);
                    if(previews!=null && NeedsRetry(tex)){
                        // Keep a bounded local preview only when the second pass
                        // also fails. Never invent missing terms or expose a hidden row.
                        var scale=Math.Min(1,Math.Min(800d/part.Box.Width,320d/part.Box.Height));
                        var imageData=Vision.Encode(image,part.Box,scale);
                        if(previews.Values.Sum(v=>v.Length)+imageData.Length<=1150000)previews[tex]=imageData;
                    }
                    part.Text="\\[\n"+tex+"\n\\]";
                }
            }
            return String.Join("\n\n",parts.Select(p=>p.Text).Where(x=>!String.IsNullOrWhiteSpace(x)));
        }
        public void Release(){lock(sync){if(worker!=null)worker.Dispose();worker=null;}}
        public void Dispose(){lock(sync){disposed=true;idle.Dispose();Release();if(installer!=null)installer.Dispose();}}
    }
}
