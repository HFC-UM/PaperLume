using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace PaperLume {
    static class Json {
        public static string Pack(object item){return new JavaScriptSerializer().Serialize(item);}
        public static T Parse<T>(string json){return new JavaScriptSerializer().Deserialize<T>(json);}
    }
    class Settings {
        public string endpoint="http://127.0.0.1:11434/v1/chat/completions",model="hymt3",target="auto";
        // endpoint/model always belong to the compatible API profile after migration.
        public string provider="",localName="hymt3",runner="ollama",runnerExe="",modelFile="",modelStore="";
        public string ocrMode="auto",visionSource="",visionExe="",visionFile="",visionProjector="",pythonExe="";
        internal string ActiveVisionFile {get{return visionSource=="library"?Weights.ModelPath:visionFile;}}
        internal string ActiveProjector {get{return visionSource=="library"?Weights.ProjectorPath:visionProjector;}}
        internal string VisionKey {get{return String.Join("|",visionExe,ActiveVisionFile,ActiveProjector);}}
        internal bool Local {get{return provider=="local";}}
        internal void Migrate(){
            if(provider!="")return;
            if(Address().IsLoopback && Address().Port==11434 && Secret=="" && Address().AbsolutePath=="/v1/chat/completions"){
                provider="local";localName=model;
                endpoint="";model="";
            }else provider="api";
        }
        public string mode="paper",prompt="",selection="Ctrl+Q",capture="Ctrl+Shift+Q",toggle="Ctrl+Alt+Q";
        public string paper="#FFFEFA",ink="#303533",translation="#173F37",accent="#136D5B";
        public int sourceSize=17,resultSize=18;
        public string editKey="Ctrl+E",translateKey="Ctrl+Enter",imageKey="Ctrl+O",newKey="Ctrl+N",settingsKey="Ctrl+,";
        public string thinking="auto",effort="default";
        public bool warmup=false,joinLines=true,stream=true,sideBySide=false;
        public string[] plugins=new string[0];
        #if COMPONENT_TESTS
        public static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-preferences");
#else
        public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PaperLume");
#endif
        public static string FileName {get{return Path.Combine(Root,"preferences.json");}}
        internal string Secret="";
        internal static bool PrivateIPv4(Uri u){
            // Only literal RFC 1918 addresses. Never rely on DNS for this decision.
            if(u.HostNameType!=UriHostNameType.IPv4)return false;
            var ip=System.Net.IPAddress.Parse(u.Host).GetAddressBytes();
            return ip[0]==10 || (ip[0]==172 && ip[1]>=16 && ip[1]<=31)
                || (ip[0]==192 && ip[1]==168);
        }
        public Uri Address(){
            Uri u;
            if(!Uri.TryCreate(endpoint.Trim().TrimEnd('/'),UriKind.Absolute,out u) ||
                !(u.Scheme=="https" || (u.Scheme=="http" && (u.IsLoopback || PrivateIPv4(u)))) ||
                !string.IsNullOrEmpty(u.UserInfo) || u.Query!="" || u.Fragment!="")
                throw new ArgumentException("请使用 HTTPS，或仅在本机和可信局域网私有 IPv4 地址上使用 HTTP。密钥请单独填写。");
            if (u.AbsolutePath.EndsWith("/chat/completions"))return u;
            return new Uri(u.AbsoluteUri.TrimEnd('/')+(u.AbsolutePath=="/"?"/v1":"")+"/chat/completions");
        }
        public void Validate(){
            if(provider!="" && !Local && provider!="api")throw new ArgumentException("请选择翻译服务。");
            if(!Local || !String.IsNullOrWhiteSpace(endpoint))Address();
            if(!Local && (String.IsNullOrWhiteSpace(model)||model.Length>128))throw new ArgumentException("请填写有效的模型名。");
            if(Local){
                if(runner!="ollama" && runner!="llama" && runner!="shared")throw new ArgumentException("请选择 Ollama 或 llama.cpp。");
                if(runner=="shared" && (runnerExe!="" || modelFile!=""))throw new ArgumentException("共享 Ollama 模式只接受已安装的模型名。");
                if(modelFile=="" && (runner=="llama" || !Regex.IsMatch(localName??"","^[a-zA-Z0-9][a-zA-Z0-9_./:-]{0,126}$")))
                    throw new ArgumentException("请选择 GGUF，或填写已安装的 Ollama 模型名。");
                if((modelFile!="" || runner=="llama") && runnerExe=="")throw new ArgumentException("请先选择本地启动程序。");
            }
            if(visionSource!="" && visionSource!="library" && visionSource!="files")throw new ArgumentException("请选择有效的图文权重来源。");
            if(!new[]{"auto","paddle","paper","mixed","formula","multimodal"}.Contains(ocrMode))throw new ArgumentException("无效的识别模式。");
            if(!new[]{"auto","default","on","off"}.Contains(thinking) ||
               !new[]{"default","low","medium","high"}.Contains(effort))
                throw new ArgumentException("无效的思考模式或强度。");
            if(Local && ocrMode=="multimodal")throw new ArgumentException("大模型图文识别需要选择云端 / API 模型。");
            if(prompt==null||prompt.Length>1200)throw new ArgumentException("自定义提示词限 1200 字。");
            if(mode=="custom" && (!prompt.Contains("{target}")||!prompt.Contains("{text}")))throw new ArgumentException("自定义提示词需要包含 {target} 和 {text}。");
            if(plugins==null)plugins=new string[0];
            foreach(string color in new[]{paper,ink,translation,accent})if(!Regex.IsMatch(color,"^#[a-fA-F0-9]{6}$"))throw new ArgumentException("颜色格式不正确。");
            sourceSize=Math.Max(12,Math.Min(36,sourceSize));resultSize=Math.Max(12,Math.Min(36,resultSize));
        }
        class ApiProfile {
            public string endpoint{get;set;}
            public string model{get;set;}
            public string key{get;set;}
        }
        // Internal fields are never serialized into WebView preferences.
        Dictionary<string,ApiProfile> profiles=new Dictionary<string,ApiProfile>(StringComparer.Ordinal);
        static string ProfileId(string value){return value.Trim().TrimEnd('/');}
        void Remember(){
            string id=ProfileId(endpoint);
            if(id!="")profiles[id]=new ApiProfile{endpoint=id,model=model,key=Secret};
        }
        internal string KeyFor(string url){
            ApiProfile item;
            return profiles.TryGetValue(ProfileId(url),out item)?item.key:"";
        }
        internal void InheritProfiles(Settings previous){
            profiles=new Dictionary<string,ApiProfile>(previous.profiles,StringComparer.Ordinal);
        }
        internal object ProfileList(){
            return profiles.Values.Select(p=>new{endpoint=p.endpoint,model=p.model,hasKey=!String.IsNullOrEmpty(p.key)}).ToArray();
        }
        class Stored {
            public Settings config{get;set;}
            public string protectedKey{get;set;}
            public string vault{get;set;}
        }
        static string Decode(string blob){
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(blob),null,DataProtectionScope.CurrentUser));
        }
        public static Settings Load(){
            if(!File.Exists(FileName))return new Settings();
            var entry=Json.Parse<Stored>(File.ReadAllText(FileName));
            var settings=entry.config;

            if(!String.IsNullOrEmpty(entry.vault)){
                foreach(var p in Json.Parse<ApiProfile[]>(Decode(entry.vault)))settings.profiles[p.endpoint]=p;
                settings.Secret=settings.KeyFor(settings.endpoint);
            }else if(!String.IsNullOrEmpty(entry.protectedKey))settings.Secret=Decode(entry.protectedKey);
            settings.Migrate();settings.Validate();settings.Remember();
            return settings;
        }
        public void Save(){
            Validate();
            Remember();
            var vault=Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Pack(profiles.Values.ToArray())),null,DataProtectionScope.CurrentUser));
            Directory.CreateDirectory(Root);
            File.WriteAllText(FileName+".new",Json.Pack(new Stored{config=this,vault=vault}),new UTF8Encoding(false));
            if(File.Exists(FileName))File.Replace(FileName+".new",FileName,null);
            else File.Move(FileName+".new",FileName);
        }
    }
    static class Plugins {
        public static readonly string Dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"plugins");
        public static object Read(){
            var list=new List<object>();
            var invalid=new List<string>();
            long total=0;
            string[] paths;
            try{paths=Directory.Exists(Dir)?Directory.GetDirectories(Dir):new string[0];}
            catch{paths=new string[0];invalid.Add("无法读取扩展目录");}
            foreach(var path in paths.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Take(80)){
                string manifest=Path.Combine(path,"plugin.json");
                if(!File.Exists(manifest))continue;
                try{
                    long length=new FileInfo(manifest).Length;
                    if(length>65536 || total+length>384*1024)throw new InvalidDataException();
                    total+=length;
                    list.Add(Json.Parse<Dictionary<string,object>>(File.ReadAllText(manifest)));
                }catch{invalid.Add(Path.GetFileName(path));}
            }
            return new{items=list,invalid=invalid.ToArray()};
        }
    }
}
