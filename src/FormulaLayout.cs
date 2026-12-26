using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace PaperLume {
    // Separate a centered display equation from prose and right-margin numbers.
    // The threshold follows the median height of ink rows, not display DPI.
    sealed class Region {
        public Rectangle Box;
        public string Number="";
        public bool Math,MultiLine;
        public string Text;
    }
    static class FormulaLayout {
        static unsafe bool[] Ink(Bitmap image){
            int w=image.Width,h=image.Height;
            var result=new bool[w*h];
            using(var rgb=new Bitmap(w,h,PixelFormat.Format24bppRgb)){
                using(var g=Graphics.FromImage(rgb)){g.Clear(Color.White);g.DrawImageUnscaled(image,0,0);}
                var data=rgb.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,rgb.PixelFormat);
                try{
                    int dark=0;
                    for(int y=0;y<h;y++){
                        byte* row=(byte*)data.Scan0+y*data.Stride;
                        for(int x=0;x<w;x++){
                            bool black=row[3*x]+2*row[3*x+1]+row[3*x+2]<4*156;
                            result[y*w+x]=black;
                            if(black)dark++;
                        }
                    }
                    if(dark>result.Length/2)for(int i=0;i<result.Length;i++)result[i]=!result[i];
                }finally{rgb.UnlockBits(data);}
            }
            return result;
        }
        static Rectangle Expand(Rectangle box,int padding,Size size){
            box.Inflate(padding,padding);
            return Rectangle.Intersect(new Rectangle(Point.Empty,size),box);
        }
        // Inspect the equation after cropping its number. Keep the rows together:
        // a leading + or an alignment indent depends on the preceding line.
        static bool HasRowGap(bool[] ink,int width,Rectangle area){
            if(area.Height<40)return false;
            int gap=0,top=-1,minRow=Math.Max(8,area.Height/6),minGap=Math.Max(3,area.Height/18);
            for(int y=area.Top;y<area.Bottom;y++){
                int x=area.Left;
                while(x<area.Right && !ink[y*width+x])x++;
                if(x==area.Right){gap++;continue;}
                if(top<0)top=y;
                if(gap>=minGap && y-gap-top>=minRow && y<area.Bottom-minRow)return true;
                gap=0;
            }
            return false;
        }
        public static List<Region> Analyze(Bitmap image,Ocr ocr,bool single,CancellationToken token){
            var ink=Ink(image);
            int w=image.Width,h=image.Height;
            var lines=new List<Rectangle>();
            for(int y=0;y<h;y++){
                int left=w,right=-1;
                for(int x=0;x<w;x++)if(ink[y*w+x]){left=Math.Min(left,x);right=x;}
                if(right<left)continue;
                var row=Rectangle.FromLTRB(left,y,right+1,y+1);
                int i=lines.Count-1;
                if(i>=0 && lines[i].Bottom==y)lines[i]=Rectangle.Union(lines[i],row);
                else lines.Add(row);
            }
            if(lines.Count==0)throw new InvalidOperationException("图片中没有检测到文字或公式。");
            int median=lines.Select(r=>r.Height).OrderBy(x=>x).ElementAt(lines.Count/2);
            int gap=Math.Max(4,(int)Math.Round(.68*median));
            var groups=new List<Rectangle>();
            foreach(var r in lines){
                int i=groups.Count-1;
                if(i<0 || (!single && r.Top-groups[i].Bottom>=gap))groups.Add(r);
                else groups[i]=Rectangle.Union(groups[i],r);
            }
            int margin=groups.Min(r=>r.Left);
            int pad=Math.Min(12,Math.Max(3,gap/2));
            var parts=new List<Region>();
            if(groups.Count>60)throw new InvalidOperationException("请每次只框选一栏或一段文字。");
            foreach(var area in groups){
                token.ThrowIfCancellationRequested();
                var part=new Region{Box=Expand(area,pad,image.Size),Math=single};
                // Look for a detached, narrow right footer such as (12a).
                int blank=0;
                for(int x=area.Right-1;x>area.Left+area.Width*.63;x--){
                    bool used=false;
                    for(int y=area.Top;y<area.Bottom;y++)if(ink[y*w+x]){used=true;break;}
                    if(used){blank=0;continue;}
                    if(++blank<Math.Max(7,Math.Min(median,w*.047)))continue;
                    int cut=x+blank/2;
                    var number=Expand(Rectangle.FromLTRB(cut,area.Top,area.Right,area.Bottom),pad,image.Size);
                    using(var crop=image.Clone(number,PixelFormat.Format24bppRgb)){
                        string label=ocr.Read(crop,token).Trim();
                        var m=Regex.Match(label,@"^[（(]\s*(\d{1,4}(?:\.\d+)?[a-z]?)\s*[）)]$");
                        if(m.Success){
                            part.Number=m.Groups[1].Value;
                            part.Math=true;
                            part.Box=Rectangle.FromLTRB(part.Box.Left,part.Box.Top,cut,part.Box.Bottom);
                        }
                    }
                    break;
                }
                if(!part.Math && area.Left-margin>w*.10 && area.Width<w*.81 && area.Height>median*1.21)
                    part.Math=true;
                if(part.Math)part.MultiLine=HasRowGap(ink,w,part.Box);
                parts.Add(part);
            }
            return parts;
        }
    }
}
