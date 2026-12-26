using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Collections.Generic;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace PaperLume {
    // PP-OCRv6 small: DB probability map -> horizontal line crops -> CTC.
    // The only cached objects are the two CPU sessions and the vocabulary.
    sealed class Ocr : IDisposable {
        readonly object gate=new object();
        InferenceSession det, rec;
        string[] alphabet;
        readonly Timer idle;
        const int lifetime=90000;
        public Ocr() { idle=new Timer(_=>Release(),null,Timeout.Infinite,Timeout.Infinite); }
        void Load(){
            if (det!=null && rec!=null) return;
            string d=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"models");
            var chars=new List<string>{""};
            chars.AddRange(File.ReadAllLines(Path.Combine(d,"ppocrv6_dict.txt"), Encoding.UTF8));
            chars.Add(" "); alphabet=chars.ToArray();
            using(var opt=new SessionOptions()){
                opt.IntraOpNumThreads=Math.Min(4,Math.Max(1,Environment.ProcessorCount/2));
                opt.InterOpNumThreads=1;
                opt.EnableMemoryPattern=false;
                opt.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
                if(det==null)det=new InferenceSession(Path.Combine(d,"PP-OCRv6_small_det.onnx"),opt);
                if(rec==null)rec=new InferenceSession(Path.Combine(d,"PP-OCRv6_small_rec.onnx"),opt);
            }
        }
        void Release(){
            lock(gate){
                if(det!=null)det.Dispose();if(rec!=null)rec.Dispose();
                rec=det=null;alphabet=null;
            }
        }
        public void Dispose(){ idle.Dispose(); Release(); }
        static bool Dark(Bitmap b){
            long sum=0;int n=0;
            for(int y=0;y<b.Height;y+=Math.Max(1,b.Height/16))
                for(int x=0;x<b.Width;x+=Math.Max(1,b.Width/32)){
                    var c=b.GetPixel(x,y);sum+=c.R+2*c.G+c.B;n++;
                }
            return sum < 4*112*n;
        }
        static unsafe DenseTensor<float> Input(Bitmap source,Rectangle crop,int w,int h,bool detect,bool invert){
            var a=new float[w*h*3];
            int wh=w*h;
            using(var b=new Bitmap(w,h,PixelFormat.Format24bppRgb)){
                using(var g=Graphics.FromImage(b)){
                    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.Clear(invert?Color.Black:Color.White);
                    g.DrawImage(source,new Rectangle(0,0,w,h),crop,GraphicsUnit.Pixel);
                }
                var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,b.PixelFormat);
                try{
                    float[] mean=detect?new float[]{.485f,.456f,.406f}:new float[]{.5f,.5f,.5f};
                    float[] sd=detect?new float[]{.229f,.224f,.225f}:new float[]{.5f,.5f,.5f};
                    for(int c=0;c<3;c++){
                        float k=(invert?-1:1)/(255f*sd[c]),offset=((invert?1:0)-mean[c])/sd[c];
                        for(int y=0;y<h;y++){
                            byte* row=(byte*)data.Scan0+y*data.Stride+c;
                            int idx=c*wh+y*w;
                            for(int x=0;x<w;x++)a[idx+x]=row[3*x]*k+offset;
                        }
                    }
                }finally{b.UnlockBits(data);}
            }
            return new DenseTensor<float>(a,new int[]{1,3,h,w});
        }
        static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> Run(InferenceSession s,DenseTensor<float> t){
            return s.Run(new[]{NamedOnnxValue.CreateFromTensor("x",t)});
        }
        static List<Rectangle> Lines(float[] map,int w,int h,Size size){
            var parts=new List<Rectangle>();
            var fifo=new int[w*h];
            for(int i=0;i<map.Length;i++){
                if(map[i]<.3f)continue;
                int left=w,right=0,top=h,bottom=0,n=1;
                fifo[0]=i;float score=map[i];map[i]=0;
                for(int j=0;j<n;j++){
                    int y=fifo[j]/w,x=fifo[j]-y*w;
                    left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                    for(int yy=Math.Max(0,y-1);yy<=Math.Min(h-1,y+1);yy++)
                        for(int xx=Math.Max(0,x-1);xx<=Math.Min(w-1,x+1);xx++){
                            int a=yy*w+xx;
                            if(map[a]<.3f)continue;
                            fifo[n++]=a;score+=map[a];map[a]=0;
                        }
                }
                if(n<12 || score/n<.47f || bottom-top<2 || right-left<2)continue;
                parts.Add(Rectangle.FromLTRB(left,top,right+1,bottom+1));
            }
            var rows=new List<Rectangle>();
            foreach(var part in parts.OrderBy(r=>r.Left)){
                int match=rows.FindLastIndex(r=>{
                    int overlap=Math.Min(part.Bottom,r.Bottom)-Math.Max(part.Top,r.Top);
                    return overlap>.53*Math.Min(r.Height,part.Height) &&
                        Math.Abs((part.Top+part.Bottom)-(r.Top+r.Bottom)) < Math.Max(r.Height,part.Height) &&
                        part.Left-r.Right<3*Math.Max(r.Height,part.Height);
                });
                if(match<0)rows.Add(part);else rows[match]=Rectangle.Union(rows[match],part);
            }
            var result=new List<Rectangle>();
            foreach(var r in rows.OrderBy(r=>r.Top+r.Height/2).ThenBy(r=>r.Left)){
                double pad=r.Height*.68, sx=(double)size.Width/w, sy=(double)size.Height/h;
                var box=Rectangle.FromLTRB(Math.Max(0,(int)((r.Left-pad)*sx)),Math.Max(0,(int)((r.Top-pad)*sy)),
                    Math.Min(size.Width,(int)Math.Ceiling((r.Right+pad)*sx)),Math.Min(size.Height,(int)Math.Ceiling((r.Bottom+pad)*sy)));
                if(box.Width>2 && box.Height>2)result.Add(box);
            }
            return result;
        }
        unsafe string Decode(Bitmap image,Rectangle line,bool invert){
            int w=Math.Min(2304,Math.Max(16,(int)Math.Ceiling(48.0*line.Width/line.Height/8)*8));
            using(var output=Run(rec,Input(image,line,w,48,false,invert))){
                var tensor=output.First().AsTensor<float>();
                int count=tensor.Dimensions.ToArray()[2];
                if(count!=alphabet.Length)throw new InvalidDataException("OCR 字典不匹配");
                // Read the model's native output in place instead of copying all class scores.
                var scores=((DenseTensor<float>)tensor).Buffer;
                if(scores.Length%count!=0)throw new InvalidDataException();
                using(var pin=scores.Pin()){
                float* a=(float*)pin.Pointer;
                var text=new StringBuilder();int last=-1,num=0;double score=0;
                for(int offset=0;offset<scores.Length;offset+=count){
                    int best=0;
                    for(int i=1;i<count;i++)if(a[offset+i]>a[offset+best])best=i;
                    if(best!=0 && best!=last){text.Append(alphabet[best]);score+=a[offset+best];num++;}
                    last=best;
                }
                return num>0 && score/num>.38?text.ToString().Trim():"";
                }
            }
        }
        public string Read(Bitmap image,CancellationToken token){
            lock(gate){
                token.ThrowIfCancellationRequested();
                idle.Change(Timeout.Infinite,Timeout.Infinite);
                try{
                    Load();
                    int max=Math.Max(image.Width,image.Height);
                    double scale=Math.Min(1536.0/max,Math.Max(1,Math.Min(2,720.0/max)));
                    int w=Math.Max(32,(int)Math.Round(scale*image.Width/32)*32);
                    int h=Math.Max(32,(int)Math.Round(scale*image.Height/32)*32);
                    var all=new Rectangle(Point.Empty,image.Size);
                    bool invert=Dark(image);
                    List<Rectangle> rows;
                    using(var results=Run(det,Input(image,all,w,h,true,invert))){
                        var map=results.First().AsTensor<float>();
                        var shape=map.Dimensions.ToArray();
                        rows=Lines(((DenseTensor<float>)map).Buffer.ToArray(),shape[3],shape[2],image.Size);
                    }
                    if(rows.Count==0 && image.Width>image.Height*1.5)rows.Add(all);
                    if(rows.Count>160)throw new InvalidOperationException("请缩小截图范围，每次框选一栏。");
                    var lines=new List<string>();
                    foreach(var r in rows){
                        token.ThrowIfCancellationRequested();
                        string s=Decode(image,r,invert);
                        if(s.Length>0)lines.Add(s);
                    }
                    return String.Join("\n",lines);
                } finally { idle.Change(lifetime,Timeout.Infinite); }
            }
        }
    }
}
