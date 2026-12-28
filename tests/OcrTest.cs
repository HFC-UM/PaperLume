using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using PaperLume;
class OcrTest {
    static void CheckMath(){
        const string bad=@"\begin{array}{c}{x}\\{{\phantom{\quad~+\sum_i y_i}}}\end{array}";
        if(!Formula.NeedsRetry(bad)||!Formula.NeedsRetry(@"\begin{array}{c}{{a}\\b\end{array}")||
           !Formula.NeedsRetry(@"\begin{matrix}a\end{array}")||Formula.NeedsRetry(@"\{i\in \mathcal{S}\}"))
            throw new Exception("Unexpected OCR repair decision");
        const string terms=@"a=\hat{x}\\+\frac{\alpha}{n}\sum_{i=1}^{n}x_i";
        string tex=Formula.Display(@"\[\begin{array}{c}"+terms+@"\end{array}\]","8");
        if(tex!=@"\begin{gathered}"+terms+@"\end{gathered} \tag{8}"||Formula.NeedsRetry(tex))
            throw new Exception("Display math normalization");
        const string matrix=@"\begin{array}{cc}x&y\\a&b\end{array} \tag{3}";
        if(Formula.Display(matrix,"3")!=matrix)throw new Exception("Changed matrix or duplicated tag");
        using(var img=new Bitmap(350,112))
        using(var g=Graphics.FromImage(img))
        using(var reader=new Ocr()){
            // Thin strokes keep the background dominant as on a printed page.
            g.Clear(Color.White);
            for(int x=10;x<=330;x+=10){
                g.FillRectangle(Brushes.Black,x,8,3,24);
                g.FillRectangle(Brushes.Black,x,42,3,60);
            }
            var rows=FormulaLayout.Analyze(img,reader,true,System.Threading.CancellationToken.None);
            if(rows.Count!=1||!rows[0].MultiLine)throw new Exception("Multiline formula should stay together");
            g.FillRectangle(Brushes.Black,10,8,3,94);
            if(FormulaLayout.Analyze(img,reader,true,System.Threading.CancellationToken.None)[0].MultiLine)
                throw new Exception("False multi-line detection");
        }
        Console.WriteLine("PASS OCR multiline regions, retry checks, display rows and tags");
    }
    static void CheckCatalog(){
        var socket=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        socket.Start();
        try{
            int port=((System.Net.IPEndPoint)socket.LocalEndpoint).Port;
            var server=System.Threading.Tasks.Task.Run(()=>{
                using(var client=socket.AcceptTcpClient())
                using(var stream=client.GetStream()){
                    client.ReceiveTimeout=5000;
                    var reader=new System.IO.StreamReader(stream);
                    var path=reader.ReadLine();
                    bool auth=false;
                    string header;
                    while(!String.IsNullOrEmpty(header=reader.ReadLine()))
                        if(header=="Authorization: Bearer sample")auth=true;
                    string json=@"{""data"":[{""id"":""z""},{""id"":""a""},{""id"":""a""},{}]}";
                    var bytes=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: "+json.Length+"\r\n\r\n"+json);
                    stream.Write(bytes,0,bytes.Length);
                    if(!auth || path!="GET /custom/v1/models HTTP/1.1")throw new Exception("Catalog request");
                }
            });
            using(var engine=new Engine())
            using(var limit=new CancellationTokenSource(5000)){
                var s=new Settings{endpoint="http://127.0.0.1:"+port+"/custom/v1/chat/completions",Secret="sample"};
                var ids=engine.Models(s,limit.Token).GetAwaiter().GetResult();
                server.GetAwaiter().GetResult();
                if(String.Join(",",ids)!="a,z")throw new Exception("Catalog results");
                Console.WriteLine("PASS model catalog");
            }
        }finally{socket.Stop();}
    }
    static void Main(){
        CheckCatalog();
        try{CheckMath();}catch(Exception ex){
            Console.Error.WriteLine("Math check failed: "+ex.GetType().Name+" "+ex.Message);
            Environment.ExitCode=1;return;
        }
        using(var engine=new Ocr())
        foreach(bool dark in new[]{false,true}){
            using(var page=new Bitmap(820,165)){
                using(var g=Graphics.FromImage(page))
                using(var font=new Font("Times New Roman",22,GraphicsUnit.Pixel))
                using(var zh=new Font("Microsoft YaHei",23,GraphicsUnit.Pixel)){
                    var ink=dark?Brushes.White:Brushes.Black;
                    g.Clear(dark?Color.FromArgb(30,34,39):Color.White);
                    g.DrawString("A larger sample size reduces the standard error of the mean.",font,ink,24,18);
                    g.DrawString("The signal is sampled at a frequency of 500 Hz.",font,ink,24,62);
                    g.DrawString("实验结果表明，增加样本量可以降低标准误差。",zh,ink,24,102);
                }
                var watch=Stopwatch.StartNew();
                var result=engine.Read(page,CancellationToken.None);
                Console.WriteLine("OCR {0} ms\n{1}",watch.ElapsedMilliseconds,result);
                if(!result.Contains("sample size")||!result.Contains("500")||!result.Contains("实验结果"))throw new Exception("OCR text mismatch");
            }
        }
    }
}
