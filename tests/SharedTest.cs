// Local integration only. Never target a running installation on port 11434.
// Use a temporary private server and test what happens when a second client exits.
using System;
using System.Net.Http;
using System.Threading;
using PaperLume;
class SharedTest{
    static int Main(){
        using(var network=new HttpClient(new HttpClientHandler{UseProxy=false}))
        using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(110))){
            var s=new Settings();
            using(var setup=new Engine())setup.Defaults(s);
            if(s.runnerExe=="")throw new Exception("Configure local Ollama and hymt3 for this optional test.");
            using(var service=new LocalServer(s)){
                service.Prepare(network,timeout.Token).GetAwaiter().GetResult();
                var url=service.Url+"/api/ps";
                using(var client=new Engine(service.Url)){
                    s.runner="shared";s.runnerExe="";s.Secret="test-only";
                    var output=client.Chat(s,"Translate to Chinese: Hello",x=>{},timeout.Token).GetAwaiter().GetResult();
                    if(output=="" || !network.GetStringAsync(url).Result.Contains(s.localName))throw new Exception("Failed to load");
                }
                for(int i=0;i<40;i++){
                    if(!network.GetStringAsync(url).Result.Contains(s.localName)){
                        if(!service.Running)throw new Exception("Shared server should stay up");
                        Console.WriteLine("PASS shared model unloaded and Ollama still responding");return 0;
                    }
                    Thread.Sleep(150);
                }
                Console.WriteLine("Failed to unload shared model");return 1;
            }
        }
    }
}
