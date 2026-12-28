using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using PaperLume;
class NativeTest {
    static void Check(bool ok,string label){
        if(!ok)throw new Exception("Failed: "+label);
        Console.WriteLine("PASS "+label);
    }
    static void Main(){
        var weights=new Settings{visionSource="library",visionFile="user-model.gguf",visionProjector="custom-mmproj.gguf"};
        Check(weights.ActiveVisionFile==Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"weights","mineru","MinerU2.5-Flash-0.8B.Q2_K.gguf")
             && weights.ActiveProjector==Weights.ProjectorPath && Weights.Latex==Path.Combine(Weights.Root,"latexocr"),"App-relative model library");
        string libraryKey=weights.VisionKey;weights.visionSource="files";
        Check(weights.ActiveVisionFile=="user-model.gguf" && weights.ActiveProjector=="custom-mmproj.gguf" && weights.VisionKey!=libraryKey,"Restore custom model and invalidate previous session");
        var old=new Settings{model="paper-old",selection="Ctrl+Q"};old.Migrate();old.Validate();
        Check(old.Local && old.localName=="paper-old" && old.endpoint=="" && old.selection=="Ctrl+Q","Migrate legacy local alias");
        var api=new Settings{endpoint="https://example.test/v1",model="text",Secret="masked-key"};
        api.Migrate();api.Validate();
        Check(!api.Local && api.Address().Scheme=="https","Preserve older cloud profile");
        api.provider="local";api.localName="local-alias";api.Save();
        var both=Settings.Load();
        Check(both.Local && both.model=="text" && both.Secret=="masked-key" && !Json.Pack(both).Contains("masked-key"),"Separate API and local model settings");
        both.provider="api";both.Save();
        Check(!Settings.Load().Local && Settings.Load().localName=="local-alias","Switch without overwriting local settings");
        var oldBlob=System.Security.Cryptography.ProtectedData.Protect(
            System.Text.Encoding.UTF8.GetBytes("legacy-token"),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
        File.WriteAllText(Settings.FileName,Json.Pack(new{config=api,protectedKey=Convert.ToBase64String(oldBlob)}));
        var migrated=Settings.Load();
        Check(migrated.KeyFor(api.endpoint+"/")=="legacy-token","Migrate single key");
        var second=new Settings{provider="api",endpoint="https://example.test/v2",model="other",Secret="second-token"};
        second.InheritProfiles(migrated);second.Save();
        var switched=Settings.Load();
        Check(switched.KeyFor(api.endpoint)=="legacy-token" && switched.Secret=="second-token" &&
            switched.KeyFor("https://example.test/v20")=="" && switched.KeyFor("https://another.test/v2")=="","Isolate host and path after restart");
        var exposed=File.ReadAllText(Settings.FileName)+Json.Pack(switched)+Json.Pack(switched.ProfileList());
        Check(!exposed.Contains("legacy-token")&&!exposed.Contains("second-token")&&Json.Pack(switched.ProfileList()).Contains("other"),"Keep profile secrets out of UI and disk");
        switched.Secret="";switched.Save();
        var cleared=Settings.Load();
        Check(cleared.Secret=="" && cleared.KeyFor(api.endpoint)=="legacy-token","Clear only selected key");
        var cfg=new Settings{Secret="unit-test-secret",sourceSize=23,resultSize=16,
            paper="#F0F5FA",target="de",sideBySide=true,plugins=new[]{"paperlume.signal"}};
        Check(!Json.Pack(cfg).Contains(cfg.Secret),"No credential in view messages");
        Check(cfg.Address().AbsoluteUri=="http://127.0.0.1:11434/v1/chat/completions","Default Ollama target");
        cfg.endpoint="https://example.test";
        Check(cfg.Address().AbsolutePath=="/v1/chat/completions","Root API expansion");
        Check(api.thinking=="auto" && api.ocrMode!="multimodal","Fast LAN default with images opt-in");
        var vision=new Settings{provider="api",ocrMode="multimodal",thinking="on",effort="high"};
        vision.Validate();
        bool blocked=false;
        vision.provider="local";
        try{vision.Validate();}catch(ArgumentException){blocked=true;}
        Check(blocked,"Prevent sending local screenshots to API");
        blocked=false;
        try{new Settings{endpoint="http://example.test"}.Validate();}catch(ArgumentException){blocked=true;}
        Check(blocked,"Reject public HTTP host");
        foreach(var host in new[]{"10.1.2.3","172.16.0.1","172.31.255.254","192.168.1.1"}){
            var url="http://"+host+":8000/v1/chat/completions";
            Check(new Settings{endpoint=url}.Address().AbsoluteUri==url,"Private HTTP "+host);
        }
        foreach(var host in new[]{"172.15.0.1","172.32.0.1","192.169.0.1","11.0.0.1","10.1.2.3.example","user@10.1.2.3","10.1.2.3/?key=x","10.1.2.3/#x"}){
            blocked=false;
            try{new Settings{endpoint="http://"+host}.Address();}catch(ArgumentException){blocked=true;}
            Check(blocked,"Reject unsafe HTTP address "+host);
        }
        blocked=false;
        try{new Settings{mode="custom",prompt="{text}"}.Validate();}catch(ArgumentException){blocked=true;}
        Check(blocked,"Prompt variables");
        uint mods,vk;
        Check(Hotkeys.TryParse(cfg.selection,out mods,out vk)&&mods==0x4002 && vk==81,"Selection shortcut");
        Check(Hotkeys.TryParse(cfg.capture,out mods,out vk)&&mods==0x4006 && vk==81,"OCR shortcut");
        Check(Hotkeys.TryParse("Alt+F11",out mods,out vk)&&mods==0x4001 && vk==122,"Custom shortcut");
        Check(!Hotkeys.TryParse("Ctrl+C",out mods,out vk)&&!Hotkeys.TryParse("Shift+A",out mods,out vk),"Reserved shortcuts");
        uint seq=1;
        bool restored=false,read=false;
        Func<Task> tick=()=>Task.FromResult(0);
        var text=Hotkeys.Transfer(()=>true,()=>seq,()=>seq++,()=>"sample",()=>restored=true,tick).Result;
        Check(text=="sample" && restored,"Selection transfer and clipboard restore");
        text=Hotkeys.Transfer(()=>true,()=>seq,()=>{},()=>{read=true;return "stale";},()=>{},tick).Result;
        Check(text==null && !read,"Ignore unchanged clipboard");
        restored=false;
        text=Hotkeys.Transfer(()=>true,()=>seq,()=>seq++,()=>{seq++;return "race";},()=>restored=true,tick).Result;
        Check(text==null && !restored,"Respect intervening clipboard writes");
        Check(Snip.Box(new Rectangle(0,0,800,600),new Point(780,620),new Point(-1,510))==new Rectangle(0,510,780,90),"Clipped reverse-direction crop");
        Check(Json.Pack(Plugins.Read()).Contains("paperlume.signal"),"Native plugin discovery");
        Check(Settings.Root==Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-preferences"),"Isolated settings");
        Check(Hotkeys.TryParse("F8",out mods,out vk) && mods==0x4000 && vk==119,"Single function key");
        Check(Hotkeys.TryParse("Alt+Enter",out mods,out vk) && vk==13,"Enter shortcut");
        Check(!Hotkeys.TryParse("Alt+F4",out mods,out vk),"Protect exit shortcut");
        cfg.capture="F8";cfg.toggle="";cfg.editKey="Ctrl+Alt+E";cfg.translateKey="F9";
        cfg.Save();cfg.Save();
        Check(!File.ReadAllText(Settings.FileName).Contains(cfg.Secret),"No plaintext key on disk");
        var reloaded=Settings.Load();
        Check(reloaded.capture=="F8" && reloaded.toggle=="" && reloaded.editKey=="Ctrl+Alt+E" &&
              reloaded.translateKey=="F9","Persist custom and disabled shortcuts");
        Check(reloaded.Secret==cfg.Secret && reloaded.paper==cfg.paper && reloaded.sourceSize==23 && reloaded.resultSize==16 &&
             reloaded.target==cfg.target && reloaded.sideBySide && reloaded.plugins[0]==cfg.plugins[0],"DPAPI and settings round-trip");
    }
}
