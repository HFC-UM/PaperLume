// Explicit opt-in only. Run with a GGUF, ollama.exe and optionally llama-server.exe.
using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using PaperLume;
class ModelTest {
    static void Exercise(string kind,string file,string exe,string store){
        Console.WriteLine("Testing "+kind);
        var s=new Settings{provider="local",runner=kind,runnerExe=Path.GetFullPath(exe),
            modelFile=Path.GetFullPath(file),modelStore=store,Secret="must-never-send"};
        s.Validate();LocalServer.CheckConfig(s);
        using(var engine=new Engine())
        using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4))){
            var watch=Stopwatch.StartNew();
            var result=engine.Chat(s,"Translate to Chinese. Return only the translation.\n\nWe estimate the variance.",_=>{},timeout.Token).GetAwaiter().GetResult();
            if(result.Length==0)throw new Exception("Empty answer");
            Console.WriteLine("Response "+watch.ElapsedMilliseconds+"ms "+result.Substring(0,Math.Min(result.Length,80)));
            using(var p=Process.GetProcessById(engine.ServerPid)){
                if(engine.BaseUrl.EndsWith(":11434"))throw new Exception("Unexpected shared endpoint");
                engine.Release();
                if(!p.WaitForExit(5000))throw new Exception("Orphaned server");
                Console.WriteLine("PASS owned server stopped "+kind);
            }
        }
    }
    static int Main(string[] args){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        var store=Path.GetFullPath("build/test-model-store");Directory.CreateDirectory(store);
        bool failed=false;
        for(int i=1;i<args.Length;i++)try{
            Exercise(Path.GetFileName(args[i]).Equals("ollama.exe",StringComparison.OrdinalIgnoreCase)?"ollama":"llama",args[0],args[i],store);
        }catch(Exception e){Console.WriteLine(e.GetType().Name+": "+e.Message);failed=true;}
        return failed?1:0;
    }
}
