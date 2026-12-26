using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;

namespace PaperLume {
    // Each private runtime uses its own job and loopback port. Never kill by name.
    sealed class Child : IDisposable {
        public readonly Process Proc;
        OwnedJob job;
        public Child(ProcessStartInfo info){
            Proc=Process.Start(info);
            try{job=new OwnedJob(Proc);}
            catch{if(!Proc.HasExited)Proc.Kill();Proc.Dispose();throw;}
        }
        public static ProcessStartInfo StartInfo(string exe,string args){
            return new ProcessStartInfo(exe,args){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                WorkingDirectory=Path.GetDirectoryName(exe)
            };
        }
        public void Dispose(){
            var own=Interlocked.Exchange(ref job,null);
            if(own!=null){own.Dispose();Proc.Dispose();}
        }
        public static string Check(string path,string name){
            if(String.IsNullOrWhiteSpace(path)||path.IndexOfAny(new[]{'"','\r','\n'})>=0||!Path.IsPathRooted(path)||
               !(name.StartsWith(".")?Path.GetExtension(path):Path.GetFileName(path)).Equals(name,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
                throw new InvalidOperationException("请重新选择有效的 "+name+" 文件。");
            return Path.GetFullPath(path);
        }
        public static string Quote(string s){return "\""+s+"\"";}
    }
    sealed class LocalServer : IDisposable {
        public readonly string Url;
        public readonly string Model;
        public readonly string Signature;
        public readonly bool IsOllama;
        readonly string exe,store,host,gguf;
        readonly Child server;
        bool ready;
        public bool Running {get{return !server.Proc.HasExited;}}
        public int Pid {get{return server.Proc.Id;}}
        public static string Key(Settings s){return String.Join("|",s.provider,s.runner,s.runnerExe,s.localName,s.modelFile,s.modelStore);}
        static string Alias(string path){
            var f=new FileInfo(path);
            using(var sha=SHA256.Create()){
                var id=sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks));
                return "paperlume-"+BitConverter.ToString(id,0,10).Replace("-","").ToLowerInvariant();
            }
        }
        public static void CheckConfig(Settings s){
            if(!s.Local)return;
            if(s.runnerExe!="")Child.Check(s.runnerExe,s.runner=="ollama"?"ollama.exe":"llama-server.exe");
            if(s.modelFile!="")Child.Check(s.modelFile,".gguf");
            if(s.runner=="ollama" && s.modelStore!="" && (!Path.IsPathRooted(s.modelStore)||!Directory.Exists(s.modelStore)))
                throw new InvalidOperationException("找不到 Ollama 模型库，请重新选择文件夹。");
        }
        public LocalServer(Settings s,bool vision=false){
            var listener=new TcpListener(IPAddress.Loopback,0);
            listener.Start();
            try{host="127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;}
            finally{listener.Stop();}
            Url="http://"+host; Signature=vision?s.VisionKey:Key(s);
            IsOllama=!vision && s.runner=="ollama";
            exe=Child.Check(vision?s.visionExe:s.runnerExe,IsOllama?"ollama.exe":"llama-server.exe");
            gguf=vision?Child.Check(s.ActiveVisionFile,".gguf"):s.modelFile!=""?Child.Check(s.modelFile,".gguf"):"";
            store=s.modelStore;
            if(IsOllama){
                Model=gguf==""?s.localName:Alias(gguf);
                server=new Child(Ollama("serve"));
            }else{
                Model=vision?"paper-vision":"paper-translate";
                string args="-m "+Child.Quote(gguf)+" -a "+Model+" --host 127.0.0.1 --port "+host.Split(':')[1]+" -c 4096 -np 1 -ngl 99";
                if(vision)args+=" --mmproj "+Child.Quote(Child.Check(s.ActiveProjector,".gguf"));
                server=new Child(Child.StartInfo(exe,args));
            }
        }
        ProcessStartInfo Ollama(string args){
            var info=Child.StartInfo(exe,args);
            var env=info.EnvironmentVariables;
            env["OLLAMA_HOST"]=host;
            if(!String.IsNullOrWhiteSpace(store))env["OLLAMA_MODELS"]=store;
            env["OLLAMA_NUM_CTX"]="4096";env["OLLAMA_FLASH_ATTENTION"]="1";env["OLLAMA_KV_CACHE_TYPE"]="q8_0";
            env["OLLAMA_MAX_LOADED_MODELS"]="1";env["OLLAMA_KEEP_ALIVE"]="30m";
            env["OLLAMA_NO_CLOUD"]="1";
            return info;
        }
        class Info {public string name{get;set;}}
        class Tags {public Info[] models{get;set;}}
        public async Task Prepare(HttpClient client,CancellationToken token){
            if(ready && Running)return;
            for(int i=0;i<500;i++){
                token.ThrowIfCancellationRequested();
                if(!Running)throw new InvalidOperationException("启动程序已退出。请检查模型格式、内存和配套运行库。");
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
                    timeout.CancelAfter(1500);
                    try{
                        using(var r=await client.GetAsync(Url+(IsOllama?"/api/tags":"/health"),timeout.Token)){
                            if(r.IsSuccessStatusCode && Running){
                                if(IsOllama && gguf!=""){
                                    var tags=Json.Parse<Tags>(await r.Content.ReadAsStringAsync());
                                    if(tags.models==null || !tags.models.Any(m=>m.name==Model || m.name==Model+":latest"))
                                        await Import(token);
                                }
                                ready=true;return;
                            }
                        }
                    }catch(HttpRequestException){}catch(OperationCanceledException){token.ThrowIfCancellationRequested();}
                }
                await Task.Delay(180,token);
            }
            throw new InvalidOperationException("等待模型启动超时，请检查启动程序与模型。");
        }
        async Task Import(CancellationToken token){
            // FROM accepts a single, quoted absolute path. No shell, scripts or user flags.
            var file=Path.Combine(Path.GetTempPath(),"PaperLume-"+Guid.NewGuid().ToString("N")+".Modelfile");
            try{
                File.WriteAllText(file,"FROM "+Child.Quote(gguf.Replace('\\','/'))+"\n",new UTF8Encoding(false));
                using(var child=new Child(Ollama("create "+Model+" -f "+Child.Quote(file)))){
                    while(!child.Proc.HasExited)await Task.Delay(160,token);
                    if(child.Proc.ExitCode!=0)throw new InvalidOperationException("GGUF 导入失败，请检查 Ollama 版本、模型架构和磁盘空间。");
                }
            }finally{try{File.Delete(file);}catch(IOException){}}
        }
        public void Dispose(){server.Dispose();}
    }
}
