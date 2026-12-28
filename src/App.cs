using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace PaperLume {
    sealed class App : Form {
        [DllImport("user32.dll")]static extern bool ReleaseCapture();
        [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        readonly WebView2 view=new WebView2{Dock=DockStyle.Fill};
        readonly Engine engine=new Engine();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly Scanner scanner;
        CancellationTokenSource install,flashInstall;
        bool picking;
        Settings prefs;
        Hotkeys keys;
        FileSystemWatcher files;
        CancellationTokenSource request;
        bool ready,quitting,snipping,selecting,pinned,recording;
        string warning="";
        readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer{Interval=450};
        readonly EventWaitHandle awaken;
        RegisteredWaitHandle listener;
        [STAThread]static void Main(){
            bool first;
            using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PaperLume.App.1",out first)){
                if(!first){wake.Set();return;}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new App(wake));
            }
        }
        App(EventWaitHandle wake){
            awaken=wake;
            Text="纸译 · PaperLume";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            try{prefs=Settings.Load();if(!File.Exists(Settings.FileName))prefs.warmup=engine.PreheatDefault;}catch{prefs=new Settings(); warning="未能载入偏好设置，已恢复默认值。";}
            engine.Defaults(prefs);
            try{Weights.CreateFolders();}catch(IOException){}catch(UnauthorizedAccessException){}
            scanner=new Scanner(engine.PixRoot);
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterScreen;
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            float scale;using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            MinimumSize=new Size((int)(460*scale),(int)(410*scale));
            Size=new Size(Math.Min(area.Width,(int)(700*scale)),Math.Min(area.Height-8,(int)(672*scale)));
            Padding=new Padding(4);BackColor=ColorTranslator.FromHtml(prefs.paper);view.DefaultBackgroundColor=BackColor;
            Controls.Add(view);
            RestorePosition();
            ResizeEnd+=delegate{
                if(WindowState!=FormWindowState.Normal || !Visible)return;
                try{
                    Directory.CreateDirectory(Settings.Root);
                    File.WriteAllText(PositionFile,Json.Pack(new[]{Left,Top}));
                }catch(IOException){}catch(UnauthorizedAccessException){}
            };
            Shown+=Init;
            sleepTimer.Tick+=SleepView;
            VisibleChanged+=delegate{ MemoryTarget(); };
            Resize+=delegate{ MemoryTarget(); };
            FormClosed+=(s,e)=>{
                quitting=true;sleepTimer.Dispose();Cancel();if(install!=null)install.Cancel();if(flashInstall!=null)flashInstall.Cancel();if(listener!=null)listener.Unregister(null);
                if(files!=null)files.Dispose();debounce.Dispose();tray.Visible=false;tray.Dispose();
                if(keys!=null)keys.Dispose();scanner.Dispose();engine.Dispose();
            };
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312 && ready){RunHotkey(m.WParam.ToInt32());return;}
            if(m.Msg==0x84 && WindowState==FormWindowState.Normal){
                Point p=PointToClient(Cursor.Position);
                bool l=p.X<5,r=p.X>=Width-5,t=p.Y<5,b=p.Y>=Height-5;
                int side=t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:r?11:0;
                if(side!=0){m.Result=(IntPtr)side;return;}
            }
            base.WndProc(ref m);
        }
        static string PositionFile {get{return Path.Combine(Settings.Root,"window-position.json");}}
        void RestorePosition(){
            try{
                if(!File.Exists(PositionFile))return;
                var xy=Json.Parse<int[]>(File.ReadAllText(PositionFile));
                if(xy==null || xy.Length!=2 || Math.Abs((long)xy[0])>1000000 || Math.Abs((long)xy[1])>1000000)return;
                StartPosition=FormStartPosition.Manual;
                Location=new Point(xy[0],xy[1]);
                KeepOnScreen();
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        }
        void KeepOnScreen(){
            // Keep the title bar reachable after unplugging a monitor.
            var title=new Rectangle(Left,Top,Width,32);
            foreach(var screen in Screen.AllScreens){
                var overlap=Rectangle.Intersect(title,screen.WorkingArea);
                if(overlap.Width>=120 && overlap.Height>=20)return;
            }
            var area=Screen.FromRectangle(Bounds).WorkingArea;
            Location=new Point(area.Left+Math.Max(0,(area.Width-Width)/2),area.Top+Math.Max(0,(area.Height-Height)/2));
        }
        void ShowReader(){
            if(quitting || IsDisposed)return;
            if(WindowState==FormWindowState.Minimized){Show();WindowState=FormWindowState.Normal;}
            if(WindowState==FormWindowState.Normal)KeepOnScreen();
            Show();BringToFront();Activate();SetForegroundWindow(Handle);view.Focus();
            if(GetForegroundWindow()!=Handle)BeginInvoke(new Action(()=>{
                if(quitting || !Visible || WindowState==FormWindowState.Minimized || GetForegroundWindow()==Handle)return;
                // Raise above ordinary windows without changing the user's pin setting.
                try{TopMost=true;BringToFront();Activate();SetForegroundWindow(Handle);}
                finally{TopMost=pinned;}
            }));
        }
        void Conceal(){Hide();}
        readonly System.Windows.Forms.Timer sleepTimer=new System.Windows.Forms.Timer{Interval=15000};
        async void SleepView(object sender,EventArgs e){
            if(Visible || quitting){sleepTimer.Stop();return;}
            if(request!=null || install!=null || flashInstall!=null || probe!=null || listing!=null || snipping)return;
            sleepTimer.Stop();
            try{
                var core=view.CoreWebView2;
                if(await core.TrySuspendAsync() && !quitting && Visible)core.Resume();
            }catch(NotImplementedException){}catch(COMException){}catch(InvalidOperationException){}
        }
        void MemoryTarget(){
            if(!ready || quitting || view.CoreWebView2==null)return;
            try{
                if(Visible){
                    sleepTimer.Stop();
                    if(view.CoreWebView2.IsSuspended)view.CoreWebView2.Resume();
                }else sleepTimer.Start();
                view.CoreWebView2.MemoryUsageTargetLevel=prefs.Local && Visible && WindowState!=FormWindowState.Minimized
                    ?CoreWebView2MemoryUsageTargetLevel.Normal:CoreWebView2MemoryUsageTargetLevel.Low;
            }catch(NotImplementedException){}catch(COMException){}
        }
        void Quit(){quitting=true;Close();}
        void BuildTray(){
            var menu=new ContextMenuStrip();
            menu.Items.Add("打开纸译",null,(s,e)=>ShowReader());
            menu.Items.Add("截图翻译",null,(s,e)=>RunHotkey(2));
            menu.Items.Add("偏好设置",null,(s,e)=>{ShowReader();Post(new{type="settings"});});
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("释放本地模型",null,(s,e)=>Unload());
            menu.Items.Add("退出纸译",null,(s,e)=>Quit());
            tray.Icon=Icon;tray.Text="纸译 · PaperLume";tray.ContextMenuStrip=menu;
            tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left) ShowReader();};tray.Visible=true;
        }
        async void Init(object sender,EventArgs e){
            try{
                int round=2;DwmSetWindowAttribute(Handle,33,ref round,4);
                listener=ThreadPool.RegisterWaitForSingleObject(awaken,(a,b)=>{if(!quitting)BeginInvoke(new Action(()=>ShowReader()));},null,-1,false);
                keys=new Hotkeys(Handle);
                var errors=keys.Apply(prefs);
                if(errors!="")warning+=errors+"，请在设置中改键。";
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Settings.Root,"WebView2"));
                await view.EnsureCoreWebView2Async(env);
                var core=view.CoreWebView2;
                if(view.DeviceDpi>=115)view.ZoomFactor=0.90;
                core.Settings.AreDevToolsEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;
                core.Settings.IsGeneralAutofillEnabled=false;core.Settings.IsPasswordAutosaveEnabled=false;
                core.Settings.IsZoomControlEnabled=false;core.Settings.AreBrowserAcceleratorKeysEnabled=false;
                bool initial=true;
                core.NavigationStarting+=(s,a)=>{a.Cancel=!initial;initial=false;};
                core.PermissionRequested+=(s,a)=>{a.State=CoreWebView2PermissionState.Deny;};
                core.NewWindowRequested+=(s,a)=>{a.Handled=true;};
                core.WebMessageReceived+=(s,a)=>Receive(a.WebMessageAsJson);
                using(var stream=typeof(App).Assembly.GetManifestResourceStream("paper.html"))
                using(var reader=new StreamReader(stream))core.NavigateToString(reader.ReadToEnd());
                BuildTray();
                StartWatching();
            }catch(Exception ex){
                MessageBox.Show("无法打开纸译。请检查 WebView2 运行时和同目录 DLL。\n"+ex.Message,Text);Quit();
            }
        }
        void StartWatching(){
            try{
                if(!Directory.Exists(Plugins.Dir))return;
                files=new FileSystemWatcher(Plugins.Dir){IncludeSubdirectories=true,SynchronizingObject=this};
                debounce.Tick+=(s,e)=>{debounce.Stop();Post(new{type="plugins",plugins=Plugins.Read()});};
                FileSystemEventHandler refresh=(s,e)=>{debounce.Stop();debounce.Start();};
                files.Created+=refresh;files.Changed+=refresh;files.Deleted+=refresh;files.Renamed+=(s,e)=>refresh(s,e);
                files.EnableRaisingEvents=true;
            }catch{warning+="扩展目录无法监听，可手动刷新。";}
        }
        void Post(object data){
            if(ready && !quitting && !IsDisposed)view.CoreWebView2.PostWebMessageAsJson(Json.Pack(data));
        }
        void Notice(string msg){Post(new{type="notice",text=msg});}
        void Cancel(){if(request!=null)request.Cancel();request=null;}
        async void RunHotkey(int code){
            if(!ready||snipping||selecting||picking||quitting)return;
            bool ownWindow=GetForegroundWindow()==Handle;
            if(recording && ownWindow){
                Post(new{type="record",text=code==1?prefs.selection:code==2?prefs.capture:prefs.toggle});
                return;
            }
            if(code==3){if(Visible && ownWindow)Conceal();else ShowReader();return;}
            try{
                if(code==1){
                    selecting=true;
                    if(ownWindow){Post(new{type="selfSelection"});return;}
                    string text=await Hotkeys.ReadSelection();
                    ShowReader();
                    if(String.IsNullOrWhiteSpace(text))Notice("没有读到选区。请重新选字，或改用截图翻译。");
                    else Post(new{type="source",text=text,source="selection"});
                }else if(code==2){
                    snipping=true;
                    bool visible=Visible;Hide();await Task.Delay(160);
                    Bitmap image;
                    using(var snip=new Snip()){snip.ShowDialog();image=snip.Result;}
                    // Finish modal focus restoration before activating the reader.
                    await Task.Yield();
                    if(quitting){if(image!=null)image.Dispose();return;}
                    if(image==null){
                        if(visible){
                            if(WindowState==FormWindowState.Minimized)Show();
                            else ShowReader();
                        }
                        return;
                    }
                    ShowReader();
                    Scan(image);
                }
            }catch(OperationCanceledException){}
            catch{ShowReader();Post(new{type="scanError",text=code==2?"截图识别失败，请检查 models 目录和 ONNX Runtime。":"无法读取选区，请尝试手动粘贴。"});}
            finally{snipping=selecting=false;}
        }
        async void Scan(Bitmap bitmap){
            Cancel();
            var options=prefs;
            using(bitmap)
            using(var task=new CancellationTokenSource(TimeSpan.FromMinutes(3))){
                request=task;
                Post(new{type="scanning"});
                IProgress<string> progress=new Progress<string>(name=>{if(request==task)Post(new{type="recognizing",text=name});});
                try{
                    var result=await Task.Run(()=>scanner.Read(bitmap,options,engine,progress.Report,task.Token));
                    if(request!=task)return;
                    if(String.IsNullOrWhiteSpace(result.Text))Post(new{type="scanError",text="未检测到文字，请放大页面后重新框选。"});
                    else Post(new{type="source",text=result.Text,source="ocr",label=result.Label,warning=result.Warning,previews=result.Previews});
                }catch(Exception e){
                    if(request==task)Post(new{type="scanError",text=task.IsCancellationRequested?"识别超时，请缩小截图范围。":
                        e is InvalidOperationException?e.Message:options.ocrMode=="multimodal"?"图文请求失败，请检查模型和网络。":"图片识别失败，请检查识别模式、权重和运行库。"});
                }finally{if(request==task)request=null;}
            }
        }
        void Unload(){
            Cancel();Post(new{type="stopped"});scanner.Release();engine.Release();
            Notice("已释放纸译的本地模型，下次使用时重新加载。");
        }
        void Pick(string id){
            if(picking||quitting)return;
            picking=true;
            try{
                string file;
                if(id=="modelStore" || id=="weightsDir"){
                    using(var d=new FolderBrowserDialog()){
                        d.Description=id=="modelStore"?"选择 Ollama 模型库，包含 blobs 和 manifests 目录":"选择包含 weights.pth 和 image_resizer.pth 的目录";
                        if(d.ShowDialog(this)!=DialogResult.OK)return;
                        file=d.SelectedPath;
                    }
                }else{
                    using(var d=new OpenFileDialog{CheckFileExists=true,Multiselect=false,RestoreDirectory=true}){
                        switch(id){
                            case "runnerExe":d.Filter="推理程序|ollama.exe;llama-server.exe";break;
                            case "modelFile":case "visionFile":case "visionProjector":d.Filter="GGUF 模型|*.gguf";break;
                            case "visionExe":d.Filter="llama.cpp 服务程序|llama-server.exe";break;
                            case "pythonExe":d.Filter="Python 解释器|python.exe";break;
                            case "image":d.Filter="论文截图|*.png;*.jpg;*.jpeg;*.bmp";break;
                            default:return;
                        }
                        if(d.ShowDialog(this)!=DialogResult.OK)return;
                        file=d.FileName;
                    }
                }
                if(id=="image"){
                    using(var image=Image.FromFile(file)){
                        if((long)image.Width*image.Height>24000000){Notice("图片过大，请直接框选论文中的一栏。");return;}
                        Scan(new Bitmap(image));
                    }
                }else Post(new{type="picked",id=id,text=file});
            }catch{Notice("无法读取文件，请重新选择。");}
            finally{picking=false;}
        }
        async void Install(string python,string from){
            if(install!=null)return;
            using(var task=new CancellationTokenSource(TimeSpan.FromMinutes(25))){
                install=task;string error="";
                try{
                    await scanner.Latex.Install(python,from,phase=>Post(new{type="installing",phase=phase}),task.Token);
                }catch(Exception e){
                    error=task.IsCancellationRequested?"安装已停止，可重新安装。":e is InvalidOperationException?e.Message:"请检查 Python 解释器和安装目录权限。";
                }finally{
                    install=null;
                    Post(new{type="installed",installed=scanner.Latex.Available,error=error});
                }
            }
        }
        async void InstallFlash(){
            if(flashInstall!=null)return;
            using(var task=new CancellationTokenSource(TimeSpan.FromMinutes(90))){
                flashInstall=task;
                var progress=new Progress<string>(msg=>{if(flashInstall==task)Post(new{type="flashProgress",text=msg});});
                string error="";
                try{
                    await Task.Run(()=>Weights.InstallFlash(progress,task.Token));
                }catch(Exception e){
                    error=task.IsCancellationRequested?"已停止，可继续下载。":e is InvalidOperationException?e.Message:
                        e is UnauthorizedAccessException?"请将纸译放在有写入权限的目录。":"下载未完成。请检查网络和可用磁盘空间，再点继续下载。";
                }finally{
                    flashInstall=null;
                    Post(new{type="flashDone",weights=Weights.Status(),error=error});
                }
            }
        }
        class MessageData {
            public string type="",text="",key="",id="";
            public Settings prefs=null;public bool clearKey=false;
            public int sourceSize=0,resultSize=0;
            public string target="",folder="";
            public bool load=false;
        }
        void Receive(string json){
            try{
                var m=Json.Parse<MessageData>(json);
                switch(m.type){
                    case "ready":
                        ready=true;MemoryTarget();
                        Post(new{type="init",prefs=prefs,hasKey=prefs.Secret!="",plugins=Plugins.Read(),warning=warning,weights=Weights.Status(),installed=scanner.Latex.Available});
                        if(prefs.warmup && prefs.Local)Warmup(false);
                        break;
                    case "record":recording=m.text=="on";break;
                    case "move":if(WindowState==FormWindowState.Normal){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}break;
                    case "expand":MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=WindowState==FormWindowState.Normal?FormWindowState.Maximized:FormWindowState.Normal;break;
                    case "hide":Conceal();break;
                    case "min":WindowState=FormWindowState.Minimized;break;
                    case "quit":BeginInvoke(new Action(Quit));break;
                    case "unload":Unload();break;
                    case "pick":BeginInvoke(new Action(()=>Pick(m.id)));break;
                    case "weights":Weights.CreateFolders();Process.Start(new ProcessStartInfo(Weights.Root){UseShellExecute=true});break;
                    case "checkWeights":Post(new{type="weightState",weights=Weights.Status(),installed=scanner.Latex.Available});break;
                    case "installFlash":InstallFlash();break;
                    case "stopFlash":if(flashInstall!=null)flashInstall.Cancel();break;
                    case "install":Install(m.text,m.folder);break;
                    case "stopInstall":if(install!=null)install.Cancel();break;
                    case "pin":TopMost=pinned=!pinned;Post(new{type="pin",value=pinned});break;
                    case "models":ListModels(m);break;
                    case "probe":Probe(m);break;
                    case "save":Save(m);break;
                    case "quick":
                        prefs.sourceSize=m.sourceSize;prefs.resultSize=m.resultSize;prefs.target=m.target;prefs.Save();break;
                    case "copy":if(m.text.Length>0){Clipboard.SetText(m.text);Notice("已复制 Markdown 源码");}break;
                    case "paste":
                        var text=Clipboard.GetText();
                        if(!String.IsNullOrWhiteSpace(text))Post(new{type="source",text=text,source="manual"});
                        else if(Clipboard.ContainsImage()){using(var img=Clipboard.GetImage()){if(img!=null)Scan(new Bitmap(img));}}
                        else Notice("剪贴板没有文本或图片");break;
                    case "capture":RunHotkey(2);break;
                    case "cancel":Cancel();break;
                    case "chat":Translate(m.id,m.text);break;
                    case "plugins":Post(new{type="plugins",plugins=Plugins.Read()});break;
                    case "folder":Directory.CreateDirectory(Plugins.Dir);Process.Start(new ProcessStartInfo(Plugins.Dir){UseShellExecute=true});break;
                }
            }catch(ArgumentException ex){Notice(ex.Message);}
            catch(InvalidOperationException ex){Notice(ex.Message);}
            catch{Notice("操作失败，请检查剪贴板、设置内容与目录权限。");}
        }
        CancellationTokenSource listing;
        string PendingKey(MessageData m,string endpoint){
            if(m.clearKey)return "";
            if(m.key.Trim()!="")return m.key.Trim();
            if(prefs.Secret!="" && endpoint!=prefs.endpoint)
                throw new ArgumentException("接口地址已改变，请重新输入 API Key 或勾选清除已存密钥。");
            return prefs.Secret;
        }
        async void ListModels(MessageData m){
            if(listing!=null)listing.Cancel();
            using(var c=new CancellationTokenSource(TimeSpan.FromSeconds(20))){
                listing=c;
                string text;
                string[] models=new string[0];
                bool validating=true;
                try{
                    var s=new Settings{provider="api",endpoint=m.text};
                    s.Address();
                    s.Secret=PendingKey(m,s.endpoint);
                    validating=false;
                    models=await engine.Models(s,c.Token);
                    text=models.Length==0?"没有返回模型，请手动输入 ID。":"列出 "+models.Length+" 个模型，请选择后测试聊天权限。";
                }catch(Exception e){
                    text=c.IsCancellationRequested?"查询超时，请重试。":
                        (validating && e is ArgumentException || e.GetType()==typeof(InvalidOperationException) && e.Message.StartsWith("HTTP "))?e.Message:
                        "查询失败，请检查网络和接口，或手动填写模型 ID。";
                }
                if(listing==c){listing=null;Post(new{type="models",id=m.id,models=models,text=text});}
            }
        }
        CancellationTokenSource probe;
        async void Probe(MessageData m){
            if(probe!=null)probe.Cancel();
            using(var c=new CancellationTokenSource(TimeSpan.FromSeconds(30))){
                probe=c;
                string result;
                bool validating=true;
                try{
                    var s=m.prefs;
                    s.provider="api";
                    s.Validate();
                    s.Secret=PendingKey(m,s.endpoint);
                    validating=false;
                    var watch=Stopwatch.StartNew();
                    await engine.Chat(s,"Reply only with OK.",_=>{},c.Token);
                    result="连接成功 · 模型已回复（"+watch.ElapsedMilliseconds+" ms）。如有修改，请保存设置。";
                }catch(Exception e){
                    result=c.IsCancellationRequested?"请求超时（30 秒），请检查网络或稍后重试。":
                        e is HttpRequestException?"无法连接，请检查网络、代理和接口地址。":
                        e.GetType()==typeof(InvalidOperationException) || validating && e is ArgumentException?e.Message:
                        "请检查模型名称、API Key 格式和接口兼容性。";
                }
                if(probe==c){probe=null;Post(new{type="probe",id=m.id,text=result});}
            }
        }
        void Save(MessageData m){
            Settings next=m.prefs;next.Validate();
            bool changed=LocalServer.Key(next)!=LocalServer.Key(prefs);
            if(next.Local && (changed||m.load))LocalServer.CheckConfig(next);
            if(next.ocrMode=="paper" && !Vision.Available(next))throw new ArgumentException("图文模型文件不存在，请在「识别」中重新选择。");
            if(next.endpoint!=prefs.endpoint && prefs.Secret!="" && String.IsNullOrWhiteSpace(m.key) && !m.clearKey)
                throw new ArgumentException("更换服务时请重新填写密钥或勾选清除密钥。");
            next.Secret=m.clearKey?"":m.key.Trim()!=""?m.key.Trim():prefs.Secret;
            bool change=next.selection!=prefs.selection || next.capture!=prefs.capture || next.toggle!=prefs.toggle;
            string errors=change?keys.Apply(next):"";
            if(errors!="")Post(new{type="keyError",text=errors});
            if(errors!=""){keys.Apply(prefs);throw new ArgumentException(errors+"，请换一个组合键。");}
            try{next.Save();}catch{if(change)keys.Apply(prefs);throw;}
            bool switched=changed||next.endpoint!=prefs.endpoint||next.model!=prefs.model;
            if(switched||m.load){Cancel();Post(new{type="stopped"});}
            if(switched)engine.Release();
            if(next.ocrMode!=prefs.ocrMode || next.VisionKey!=prefs.VisionKey){
                Cancel();Post(new{type="stopped"});scanner.Release();
            }
            prefs=next;MemoryTarget();BackColor=ColorTranslator.FromHtml(prefs.paper);
            Post(new{type="saved",prefs=prefs,hasKey=prefs.Secret!="",loading=m.load});
            if(m.load && prefs.Local)Warmup(true);
        }
        async void Warmup(bool show){
            using(var c=new CancellationTokenSource(TimeSpan.FromMinutes(8))){
                request=c;Post(new{type="warming",value=true,importing=show && prefs.modelFile!=""});
                try{await engine.Chat(prefs,"将以下内容翻译成中文，只输出译文。\n\nHello",_=>{},c.Token);}
                catch(Exception e){
                    if(request==c)Notice(e is InvalidOperationException?e.Message:"模型加载未完成，请检查启动程序、模型库与模型名称。");
                    return;
                }
                finally{if(request==c)request=null;Post(new{type="warming",value=false});}
                if(show && !c.IsCancellationRequested)Notice("本地模型已就绪");
            }
        }
        async void Translate(string id,string text){
            Cancel();
            using(var c=new CancellationTokenSource(TimeSpan.FromSeconds(150))){
                request=c;
                try{
                    string value=await engine.Chat(prefs,text,t=>{if(request==c)Post(new{type="delta",id=id,text=t});},c.Token);
                    if(request==c)Post(new{type="done",id=id,text=value});
                }catch(Exception ex){
                    if(request==c){
                        string error=c.IsCancellationRequested?"模型响应超时，请缩短选区后重试。":ex is HttpRequestException?"无法连接翻译服务，请检查 Ollama 或接口地址。":
                          ex.GetType()==typeof(InvalidOperationException)?ex.Message:"无法解析模型返回的内容，请检查 Chat Completions 兼容性。";
                        Post(new{type="error",id=id,text=error});
                    }
                }finally{if(request==c)request=null;}
            }
        }
    }
}
