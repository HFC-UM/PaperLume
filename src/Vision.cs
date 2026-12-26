using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Text;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PaperLume {
    // For a single column containing prose and inline equations, recognize the
    // entire crop together. No external URL, shared server or on-disk image.
    sealed class Vision : IDisposable {
        readonly HttpClient client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromMinutes(2)};
        readonly object sync=new object();
        readonly SemaphoreSlim gate=new SemaphoreSlim(1);
        readonly Timer idle;
        LocalServer server;
        bool disposed;
        public Vision(){idle=new Timer(_=>Release(),null,-1,-1);}
        public static bool Available(Settings s){return File.Exists(s.visionExe)&&(s.visionSource=="library"?Weights.Ready:File.Exists(s.visionFile)&&File.Exists(s.visionProjector));}
        public static string Encode(Bitmap image,Rectangle box,double scale=1){
            int w=Math.Max(1,(int)Math.Round(box.Width*scale)),h=Math.Max(1,(int)Math.Round(box.Height*scale));
            using(var crop=new Bitmap(w,h,PixelFormat.Format24bppRgb))
            using(var stream=new MemoryStream()){
                using(var g=Graphics.FromImage(crop)){
                    g.Clear(Color.White);
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(image,new Rectangle(0,0,w,h),box,GraphicsUnit.Pixel);
                }
                crop.Save(stream,ImageFormat.Png);
                return Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length);
            }
        }
        class Content {public string content{get;set;}}
        class Choice {public Content message{get;set;} public string finish_reason{get;set;}}
        class Response {public Choice[] choices{get;set;}}
        internal int Pid {get{return server==null?0:server.Pid;}}
        public async Task<string> Read(Bitmap image,Settings s,CancellationToken token,double scale=1){
            await gate.WaitAsync(token);
            try{
                LocalServer current;
                lock(sync){
                    if(disposed)throw new OperationCanceledException();
                    idle.Change(-1,-1);
                    if(server==null || !server.Running || server.Signature!=s.VisionKey){
                        Release();
                        server=new LocalServer(s,true);
                    }
                    current=server;
                }
                await current.Prepare(client,token);
                token.ThrowIfCancellationRequested();
                scale=Math.Min(scale,Math.Min(1800d/Math.Max(image.Width,image.Height),Math.Sqrt(1450000d/(image.Width*image.Height))));
                var data=Encode(image,new Rectangle(Point.Empty,image.Size),scale);
                // Flash is a Qwen3.5 hybrid. Ask llama.cpp for a direct OCR response.
                bool flash=Path.GetFileName(s.ActiveVisionFile).IndexOf("Flash",StringComparison.OrdinalIgnoreCase)>=0;
                var body=new{
                    model=current.Model,temperature=0,max_tokens=2200,
                    chat_template_kwargs=new{enable_thinking=false},
                    frequency_penalty=flash?0:.05,presence_penalty=flash?0:1,
                    messages=new object[]{
                        new{role="system",content="You are a helpful assistant."},
                        new{role="user",content=new object[]{
                            new{type="image_url",image_url=new{url="data:image/png;base64,"+data}},
                            new{type="text",text="\nText Recognition:"}
                        }}
                    }
                };
                var serializer=new JavaScriptSerializer{MaxJsonLength=12000000};
                using(var message=new StringContent(serializer.Serialize(body),Encoding.UTF8,"application/json"))
                using(var resp=await client.PostAsync(current.Url+"/v1/chat/completions",message,token)){
                    if(!resp.IsSuccessStatusCode)throw new InvalidOperationException("图文识别失败，请检查配套投影文件，或缩小截图。");
                    var choice=Json.Parse<Response>(await resp.Content.ReadAsStringAsync()).choices[0];
                    var text=choice.message.content.Trim();
                    if(choice.finish_reason=="length"||text.Length==0)throw new InvalidOperationException("图文识别未完成，请单独框选一栏或一段。");
                    return text;
                }
            }catch{Release();throw;}
            finally{
                lock(sync){if(!disposed && server!=null)idle.Change(90000,-1);}
                gate.Release();
            }
        }
        public void Release(){lock(sync){if(server!=null)server.Dispose();server=null;}}
        public void Dispose(){lock(sync){disposed=true;idle.Dispose();Release();client.Dispose();}}
    }
}
