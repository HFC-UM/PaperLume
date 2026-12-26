using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PaperLume {
    // Keep optional weights beside the application. The Python environment,
    // credentials and WebView cache have separate, user-specific lifetimes.
    static class Weights {
        public static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"weights");
        public static readonly string Latex=Path.Combine(Root,"latexocr");
        public static readonly string Miner=Path.Combine(Root,"mineru");
        const string Source="https://huggingface.co/mradermacher/MinerU2.5-Flash-0.8B-GGUF/resolve/d79d10e5295fc3db844a6df23f733a65367d144c/";
        sealed class Asset {
            public readonly string Name,FileName,Hash;
            public readonly long Size;
            public Asset(string name,long size,string hash){
                Name=name;FileName=Path.Combine(Miner,name);Size=size;Hash=hash;
            }
            public bool Present {
                get{
                    try{var f=new FileInfo(FileName);return f.Exists && f.Length==Size;}
                    catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
                }
            }
            public bool Verified(string path){
                using(var input=File.OpenRead(path))
                using(var sha=SHA256.Create()){
                    return input.Length==Size && BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant()==Hash;
                }
            }
        }
        static readonly Asset Decoder=new Asset("MinerU2.5-Flash-0.8B.Q2_K.gguf",422327584,
            "fb764dfdbac4d5c5155da2b92f7655fae8900df947732e2418765012501ed389");
        static readonly Asset Projector=new Asset("MinerU2.5-Flash-0.8B.mmproj-Q8_0.gguf",115923520,
            "47423507617376ec5ded50f10f5e4b94598602eb447db3ded552336661d50a85");
        public static string ModelPath {get{return Decoder.FileName;}}
        public static string ProjectorPath {get{return Projector.FileName;}}
        public static bool Ready {get{return Decoder.Present && Projector.Present;}}
        public static void CreateFolders(){
            Directory.CreateDirectory(Latex);
            Directory.CreateDirectory(Miner);
        }
        public static object Status(){
            return new{path=Root,flash=Ready,main=Decoder.Name,projector=Projector.Name};
        }
        // Never overwrite a custom file with the same name. Resume interrupted
        // transfers, then verify the complete SHA-256 before making a GGUF visible.
        static async Task Download(HttpClient client,Asset asset,long completed,IProgress<string> progress,CancellationToken token){
            string dest=asset.FileName,temp=dest+".part";
            token.ThrowIfCancellationRequested();
            if(File.Exists(dest)){
                progress.Report("校验 "+asset.Name);
                if(asset.Verified(dest))return;
                throw new InvalidOperationException("同名文件校验失败，请先移走 "+asset.Name+" 再重试。");
            }
            long offset=File.Exists(temp)?new FileInfo(temp).Length:0;
            if(offset>=asset.Size)offset=0;
            using(var req=new HttpRequestMessage(HttpMethod.Get,Source+asset.Name)){
                if(offset>0)req.Headers.Range=new RangeHeaderValue(offset,null);
                using(var resp=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false))
                using(token.Register(resp.Dispose)){
                    resp.EnsureSuccessStatusCode();
                    if(resp.StatusCode==HttpStatusCode.PartialContent){
                        var range=resp.Content.Headers.ContentRange;
                        if(range==null || range.From!=offset || range.Length!=asset.Size)
                            throw new InvalidOperationException("下载分段无效，请重试。");
                    }else offset=0;
                    using(var input=await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var output=new FileStream(temp,offset==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None,131072,true)){
                        var buffer=new byte[131072];
                        int read,last=-1;
                        while((read=await input.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))!=0){
                            if((offset+=read)>asset.Size)throw new InvalidOperationException("权重文件大小不符。");
                            await output.WriteAsync(buffer,0,read,token).ConfigureAwait(false);
                            int pct=(int)((completed+offset)*100/(Decoder.Size+Projector.Size));
                            if(pct!=last){progress.Report("下载中  "+pct+"%");last=pct;}
                        }
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            progress.Report("校验 "+asset.Name);
            if(!asset.Verified(temp))throw new InvalidOperationException("权重文件不完整或校验失败，请重新下载。");
            token.ThrowIfCancellationRequested();
            File.Move(temp,dest);
        }
        public static async Task InstallFlash(IProgress<string> progress,CancellationToken token){
            CreateFolders();
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false})){
                client.DefaultRequestHeaders.UserAgent.ParseAdd("PaperLume/0.2.1");
                await Download(client,Projector,0,progress,token).ConfigureAwait(false);
                await Download(client,Decoder,Projector.Size,progress,token).ConfigureAwait(false);
            }
        }
    }
}
