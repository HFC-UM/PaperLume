// Only run with an explicitly configured local hymt3 model. No UI or screenshots.
using System;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Drawing;
using PaperLume;

class LocalAI {
    static int Main(){
        Console.OutputEncoding=Console.InputEncoding=new UTF8Encoding(false);
        try{
            using(var page=new Bitmap(820,72))
            using(var gfx=Graphics.FromImage(page))
            using(var font=new Font("Times New Roman",22,GraphicsUnit.Pixel))
            using(var reader=new Ocr()){
                gfx.Clear(Color.White);
                gfx.DrawString("The receiver samples the signal at a frequency of 500 Hz.",font,Brushes.Black,16,17);
                gfx.Flush();
                string text=reader.Read(page,CancellationToken.None);
                Console.WriteLine(Json.Pack(new{ocr=text}));
            }
            var settings=new Settings();
            if(!settings.Address().IsLoopback)throw new Exception();
            using(var engine=new Engine()){
                string line;
                while((line=Console.ReadLine())!=null){
                    var prompt=Json.Parse<string>(line);
                    var w=Stopwatch.StartNew();
                    var stream=new StringBuilder();
                    using(var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(120))){
                        var answer=engine.Chat(settings,prompt,t=>stream.Append(t),cancel.Token).GetAwaiter().GetResult();
                        if(answer!=stream.ToString())throw new Exception("Streaming mismatch");
                        Console.WriteLine(Json.Pack(new{answer=answer,ms=w.ElapsedMilliseconds}));
                    }
                }
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);return 1;}
    }
}
