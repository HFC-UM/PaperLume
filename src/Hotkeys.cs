using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using System.Windows.Forms;

namespace PaperLume {
    sealed class Hotkeys : IDisposable {
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr handle,int id,uint mods,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
        readonly IntPtr h;
        readonly HashSet<int> registered=new HashSet<int>();
        public Hotkeys(IntPtr handle){h=handle;}
        public void Dispose(){foreach(int id in registered)UnregisterHotKey(h,id);registered.Clear();}
        public string Apply(Settings s){
            Dispose();
            var errors=new List<string>();int index=0;
            foreach(string shortcut in new[]{s.selection,s.capture,s.toggle}){
                index++;
                if(shortcut=="")continue;
                uint mods,vk;
                if(!TryParse(shortcut,out mods,out vk))errors.Add("不支持 "+shortcut);
                else if(RegisterHotKey(h,index,mods,vk))registered.Add(index);
                else errors.Add(shortcut+" 已被占用");
            }
            return String.Join("，",errors);
        }
        internal static bool TryParse(string shortcut,out uint mods,out uint vk){
            mods=0x4000;vk=0;
            if(String.IsNullOrWhiteSpace(shortcut))return false;
            var parts=shortcut.Split('+');
            for(int i=0;i<parts.Length-1;i++){
                uint bit=parts[i]=="Alt"?1U:parts[i]=="Ctrl"?2U:parts[i]=="Shift"?4U:0U;
                if(bit==0 || (mods&bit)!=0)return false;
                mods|=bit;
            }
            string key=parts[parts.Length-1];
            if(key.Length==1 && ((key[0]>='A'&&key[0]<='Z')||(key[0]>='0'&&key[0]<='9')))vk=key[0];
            else if(key=="Enter")vk=13;
            else if(key==",")vk=188;
            else if(key.StartsWith("F")){
                int number;
                if(int.TryParse(key.Substring(1),out number)&&number>=1&&number<=11)vk=(uint)(111+number);
            }
            return vk!=0 && ((mods&3)!=0 || (vk>=112 && vk<=122)) && !((mods&7)==1 && vk==115) && !((mods&7)==2 && (key=="C"||key=="V"||key=="X"));
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr wnd,System.Text.StringBuilder name,int max);
        static bool IsConsole(IntPtr foreground){
            var cls=new System.Text.StringBuilder(128);
            GetClassName(foreground,cls,128);
            return cls.ToString()=="ConsoleWindowClass" || cls.ToString()=="CASCADIA_HOSTING_WINDOW_CLASS";
        }
        static void Key(Keys vk,bool up){keybd_event((byte)vk,0,up?2U:0U,UIntPtr.Zero);}
        public static async Task<string> ReadSelection(){
            IntPtr foreground=GetForegroundWindow();
            if(foreground==IntPtr.Zero || IsConsole(foreground))return null;
            for(int i=0;i<60 && (GetAsyncKeyState(17)<0||GetAsyncKeyState(18)<0||GetAsyncKeyState(16)<0);i++)await Task.Delay(16);
            if(GetForegroundWindow()!=foreground || GetAsyncKeyState(17)<0||GetAsyncKeyState(18)<0||GetAsyncKeyState(16)<0)return null;
            var copy=new DataObject();
            bool saved=false,empty=false;
            try{
                var old=Clipboard.GetDataObject();
                empty=old==null || old.GetFormats(false).Length==0;
                if(old!=null)foreach(string format in new[]{DataFormats.UnicodeText,DataFormats.Html,DataFormats.Rtf,DataFormats.FileDrop,DataFormats.Bitmap}){
                    if(!old.GetDataPresent(format,false))continue;
                    object item=old.GetData(format,false);
                    if(item is string || item is string[] || item is Bitmap){copy.SetData(format,false,item);saved=true;}
                }
            }catch{}
            return await Transfer(
                ()=>GetForegroundWindow()==foreground,
                ()=>GetClipboardSequenceNumber(),
                ()=>{Key(Keys.ControlKey,false);Key(Keys.C,false);Key(Keys.C,true);Key(Keys.ControlKey,true);},
                ()=>Clipboard.ContainsText()?Clipboard.GetText():null,
                ()=>{if(saved)Clipboard.SetDataObject(copy,true,3,20);else if(empty)Clipboard.Clear();},
                ()=>Task.Delay(20));
        }
        internal static async Task<string> Transfer(Func<bool> focused,Func<uint> sequence,Action copy,
            Func<string> read,Action restore,Func<Task> delay){
            if(!focused())return null;
            uint initial=sequence();
            copy();
            for(int i=0;i<38;i++){
                await delay();
                if(!focused())return null;
                uint now=sequence();
                if(now==initial)continue;
                string text;
                try{text=read();}catch{continue;}
                if(String.IsNullOrWhiteSpace(text))continue;
                // Never undo a more recent clipboard action or translate its payload.
                if(!focused() || sequence()!=now)return null;
                try{restore();}catch{}
                return text;
            }
            return null;
        }
    }

    sealed class Snip : Form {
        readonly Bitmap desktop;
        Point start;
        bool moving;
        Rectangle selection;
        public Bitmap Result;
        public Snip(){
            var area=SystemInformation.VirtualScreen;
            FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Bounds=area;
            TopMost=true;DoubleBuffered=true;Cursor=Cursors.Cross;KeyPreview=true;
            desktop=new Bitmap(area.Width,area.Height);
            using(var g=Graphics.FromImage(desktop))g.CopyFromScreen(area.Location,Point.Empty,area.Size);
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);Activate();}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left){Close();return;}
            start=e.Location;Capture=true;moving=true;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(!moving)return;
            selection=Box(ClientRectangle,start,e.Location);
            Invalidate();
        }
        internal static Rectangle Box(Rectangle area,Point a,Point b){
            return Rectangle.Intersect(area,Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y)));
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(!moving)return;
            OnMouseMove(e);Capture=false;moving=false;
            if(selection.Width>=8 && selection.Height>=8)Result=desktop.Clone(selection,desktop.PixelFormat);
            Close();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.DrawImageUnscaled(desktop,0,0);
            using(var shade=new SolidBrush(Color.FromArgb(95,12,27,32)))g.FillRectangle(shade,ClientRectangle);
            Point p=PointToClient(Cursor.Position);
            if(moving && selection.Width>0 && selection.Height>0){
                g.DrawImage(desktop,selection,selection,GraphicsUnit.Pixel);
                using(var pen=new Pen(Color.FromArgb(59,220,180),2))g.DrawRectangle(pen,selection);
                p=selection.Location;
            }
            string tip=moving?selection.Width+" × "+selection.Height+"   松开翻译":"拖动框选文字   ·   Esc 取消";
            var label=new Rectangle(Math.Max(0,Math.Min(Width-231,p.X)),Math.Max(0,p.Y-42),228,32);
            using(var brush=new SolidBrush(Color.FromArgb(18,85,75)))g.FillRectangle(brush,label);
            TextRenderer.DrawText(g,tip,SystemFonts.MessageBoxFont,label,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
        protected override void Dispose(bool disposing){if(disposing)desktop.Dispose();base.Dispose(disposing);}
    }
}
