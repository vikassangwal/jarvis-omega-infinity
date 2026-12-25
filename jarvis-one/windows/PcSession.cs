using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Forms;

sealed partial class PcSession : Form {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int kind);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern uint SendInput(uint n,Input[] items,int size);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback cb,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int max);
    [StructLayout(LayoutKind.Sequential)] struct LastInput {public uint size,time;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput data);
    static uint InputTime(){
        var data=new LastInput{size=(uint)Marshal.SizeOf(typeof(LastInput))};
        Require(GetLastInputInfo(ref data),"Cannot check local input.");return data.time;
    }
    delegate bool EnumCallback(IntPtr hwnd,IntPtr data);
    [StructLayout(LayoutKind.Sequential)] struct Mouse {public int x,y;public uint data,flags,time;public IntPtr extra;}
    [StructLayout(LayoutKind.Sequential)] struct Key {public ushort vk,scan;public uint flags,time;public IntPtr extra;}
    [StructLayout(LayoutKind.Explicit)] struct Union {[FieldOffset(0)]public Mouse mouse;[FieldOffset(0)]public Key key;}
    [StructLayout(LayoutKind.Sequential)] struct Input {public uint type;public Union value;}
    class Target {
        internal IntPtr hwnd;
        internal uint pid;
        internal string title;
        public override string ToString(){return title;}
    }
    class Item {
        internal string kind,name;
        internal AutomationElement element;
        internal System.Windows.Rect bounds;
        internal Point center;
        internal bool Matches(Item b){
            return b!=null && b.name==name && b.kind==kind && bounds==b.bounds &&
                Automation.Compare(element,b.element);
        }
    }
    class Decision {public int id {get;set;} public string action {get;set;} public string message {get;set;} public string error {get;set;}}
    class Halt:Exception {internal Halt(string reason):base(reason){}}
    readonly ComboBox windows=new ComboBox(),engine=new ComboBox();
    readonly TextBox goal=new TextBox(),write=new TextBox(),progress=new TextBox();
    readonly Button start=new Button(),stop=new Button(),refresh=new Button();
    readonly string python;
    volatile bool cancelled,running;
    Target target;
    string task,content,provider;
    Point cursor;
    readonly List<string> history=new List<string>();
    const int Hotkey=2345;
    static uint Pid(IntPtr h){uint pid;GetWindowThreadProcessId(h,out pid);return pid;}

    public PcSession(string exe,string fixedProvider){
        python=exe;
        Text="Jarvis One • PC Control";ClientSize=new Size(640,525);MinimumSize=new Size(575,540);
        StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(13,18,29);ForeColor=Color.White;
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(15),ColumnCount=2,RowCount=10};
        Controls.Add(grid);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));
        foreach(int h in new[]{35,38,34,40,32,38,36,67,45,0})
            grid.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        Action<Control,int,int,int> add=(c,x,y,n)=>{
            c.Dock=DockStyle.Fill;c.BackColor=Color.FromArgb(31,46,66);c.ForeColor=Color.White;
            if(c is Label)c.BackColor=BackColor;
            grid.Controls.Add(c,x,y);grid.SetColumnSpan(c,n);
        };
        Action<string,int> label=(s,r)=>add(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},0,r,2);
        label("1   /   एक खुली विंडो चुनें   •   Choose a visible window",0);
        windows.DropDownStyle=engine.DropDownStyle=ComboBoxStyle.DropDownList;
        add(windows,0,1,1);refresh.Text="Refresh";add(refresh,1,1,1);
        label("2   /   क्या करना है?   •   Goal for this window",2);
        goal.MaxLength=480;add(goal,0,3,2);
        label("3   /   टाइप करने का टेक्स्ट   •   Optional, for one empty field only",4);
        write.MaxLength=180;add(write,0,5,2);
        engine.Items.AddRange(new object[]{"ChatGPT • Codex","Gemini • Google"});
        engine.SelectedIndex=fixedProvider=="gemini"?1:0;engine.Enabled=fixedProvider==null;
        add(engine,0,6,2);
        label("Start shares your goal, visible control labels and action history with the selected AI. It can click navigation buttons and type once. Other clicks need review. Keep the target in front. Esc stops the session.",7);
        start.Text="Start  •  शुरू करें";stop.Text="Stop  •  Esc";stop.Enabled=false;
        add(start,0,8,1);add(stop,1,8,1);start.BackColor=Color.FromArgb(20,110,92);
        progress.Multiline=true;progress.ReadOnly=true;progress.ScrollBars=ScrollBars.Vertical;add(progress,0,9,2);
        start.Click+=async(s,e)=>await BeginSession();
        stop.Click+=(s,e)=>CancelRun();
        refresh.Click+=(s,e)=>RefreshTargets();
        FormClosing+=(s,e)=>{if(running){e.Cancel=true;CancelRun();}};
        RefreshTargets();
    }
    void RefreshTargets(){
        windows.Items.Clear();
        uint self=(uint)Process.GetCurrentProcess().Id;
        EnumWindows((h,x)=>{
            uint p=Pid(h);
            if(p==0||self==p||!IsWindowVisible(h)||IsIconic(h))return true;
            var s=new StringBuilder(200);
            if(GetWindowText(h,s,200)>0)windows.Items.Add(new Target{hwnd=h,pid=p,title=s.ToString()});
            return true;
        },IntPtr.Zero);
        windows.SelectedIndex=-1;
    }
    void CancelRun(){cancelled=true;Log("Stopping…");}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && m.WParam.ToInt32()==Hotkey){CancelRun();return;}
        base.WndProc(ref m);
    }
    void Log(string text){
        if(InvokeRequired){BeginInvoke(new Action<string>(Log),text);return;}
        progress.AppendText(text+Environment.NewLine);
    }
    static void Require(bool ok,string reason){if(!ok)throw new Halt(reason);}
    void Check(){
        Require(!cancelled,"Stopped.");
        Require(GetForegroundWindow()==target.hwnd && Pid(target.hwnd)==target.pid &&
                !IsIconic(target.hwnd) && IsWindowVisible(target.hwnd),"Window changed. Input stopped.");
        Point now;
        Require(GetCursorPos(out now)&&now==cursor,"Mouse moved. Input stopped.");
        foreach(int key in new[]{1,2,4,16,17,18,27,91,92})Require(GetAsyncKeyState(key)>=0,"User input detected. Stopped.");
    }
    static bool Sensitive(string name){
        return Regex.IsMatch(name,@"(?i)(password|passcode|secret|api.?key|token|address bar|address and search|omnibox|otp|pin\b|card number|verification|पासवर्ड|ओटीपी)");
    }
    static bool Forbidden(string name){
        return Regex.IsMatch(name,@"(?i)\b(delete|install|submit|approve|publish|send|post|remove|pay|transfer|purchase|buy|allow|confirm|grant|sign in|accept|execute|run|order|authorize|subscribe|reset|upload|checkout)\b|भेज|मिटा|हटाएँ|भुगतान|खरीद|अनुमति|इंस्टॉल");
    }
    static bool Navigation(string name){
        return Regex.IsMatch(name,@"(?i)^(next|back|previous|review|preview|search|find|zoom in|zoom out|show details|show more|details|menu|help|expand|collapse|filter|sort|refresh|अगला|आगे|पीछे|खोजें|समीक्षा|पूर्वावलोकन|मेनू)$");
    }
    static bool Empty(AutomationElement e){
        object value;
        if(e.Current.IsPassword||!e.TryGetCurrentPattern(ValuePattern.Pattern,out value))return false;
        var current=((ValuePattern)value).Current;
        return !current.IsReadOnly && String.IsNullOrEmpty(current.Value);
    }
    List<Item> Observe(bool canType){
        Check();
        var root=AutomationElement.FromHandle(target.hwnd);
        var matches=root.FindAll(TreeScope.Descendants,new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit)));
        var result=new List<Item>();
        foreach(AutomationElement e in matches){
            if(result.Count==60)break;
            try{
                var a=e.Current;
                if(!a.IsEnabled||a.IsOffscreen||a.IsPassword||a.ProcessId!=target.pid)continue;
                var b=a.BoundingRectangle;
                if(b.IsEmpty||b.Width<6||b.Height<6)continue;
                bool edit=a.ControlType==ControlType.Edit;
                if(edit && (!canType || !Empty(e)))continue;
                string name=Regex.Replace(a.Name??"",@"\s+"," ").Trim();
                if(Sensitive(name)||name.Length>86)continue;
                if(edit && name=="")name="Empty text field";
                if(!edit && (name.Length==0||Forbidden(name)||Regex.IsMatch(name,@"(?i)^(close|minimize|maximize|restore|system menu)$")))continue;
                var pt=new Point((int)(b.X+b.Width/2),(int)(b.Y+b.Height/2));
                if(GetAncestor(WindowFromPoint(pt),2)!=target.hwnd)continue;
                result.Add(new Item{element=e,name=name,kind=edit?"edit":"button",bounds=b,center=pt});
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}
        }
        Check();
        return result;
    }
    void Hit(Item item){
        Check();
        Require(GetAncestor(WindowFromPoint(item.center),2)==target.hwnd,"Target covered.");
        var top=AutomationElement.FromPoint(new System.Windows.Point(item.center.X,item.center.Y));
        bool found=false;
        for(int i=0;i<4 && top!=null;i++){
            if(Automation.Compare(top,item.element)){found=true;break;}
            top=TreeWalker.ControlViewWalker.GetParent(top);
        }
        if(item.kind=="button")Require(Regex.Replace(item.element.Current.Name??"",@"\s+"," ").Trim()==item.name,"Button changed.");
        Require(found&&item.element.Current.BoundingRectangle==item.bounds&&item.element.Current.IsEnabled&&
                !item.element.Current.IsPassword,"Control changed or covered. Stopped.");
        Check();
    }
    void SendBatch(Input[] inputs){
        Check();
        Require(SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input)))==inputs.Length,"Windows blocked input.");
    }
    void ClickTarget(Item item){
        Hit(item);
        Require(SetCursorPos(item.center.X,item.center.Y),"Mouse unavailable.");
        cursor=item.center;
        Thread.Sleep(100);
        Hit(item);
        if(item.kind=="edit")Require(Empty(item.element),"Field already contains text.");
        SendBatch(new[]{new Input{value=new Union{mouse=new Mouse{flags=2}}},
                        new Input{value=new Union{mouse=new Mouse{flags=4}}}});
        Thread.Sleep(320);
        Check();
    }
    void TypeText(Item item){
        ClickTarget(item);
        Require(Automation.Compare(AutomationElement.FocusedElement,item.element)&&Empty(item.element),"Focus changed. Text withheld.");
        var inputs=new List<Input>();
        foreach(char ch in content){
            inputs.Add(new Input{type=1,value=new Union{key=new Key{scan=ch,flags=4}}});
            inputs.Add(new Input{type=1,value=new Union{key=new Key{scan=ch,flags=6}}});
        }
        Check();
        Require(item.element.Current.HasKeyboardFocus&&!item.element.Current.IsPassword,"Lost text focus.");
        SendBatch(inputs.ToArray());
        Thread.Sleep(250);
        Check();
        var val=(ValuePattern)item.element.GetCurrentPattern(ValuePattern.Pattern);
        Require(val.Current.Value==content,"Could not confirm text. No repeat.");
    }
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    Decision Choose(List<Item> items,string script,bool canType){
        uint input=InputTime();
        var request=new {goal=task,controls=items.Select((x,i)=>new {id=i+1,kind=x.kind,label=x.name}).ToArray(),
            history=history.ToArray(),local_text_available=canType};
        var info=new ProcessStartInfo(python,"-I -B manager.py --pc-step "+provider){
            WorkingDirectory=script,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true};
        using(var p=Process.Start(info)){
            p.BeginErrorReadLine();
            var read=p.StandardOutput.ReadToEndAsync();
            byte[] raw=Encoding.UTF8.GetBytes(json.Serialize(request));
            p.StandardInput.BaseStream.Write(raw,0,raw.Length);p.StandardInput.Close();
            Halt interruption=null;
            var timer=Stopwatch.StartNew();
            while(!p.WaitForExit(90)){
                try{Check();Require(InputTime()==input,"Keyboard or mouse activity. Stopped.");Require(timer.Elapsed.TotalSeconds<190,"Timed out.");}
                catch(Halt e){interruption=e;break;}
            }
            if(interruption!=null){
                try{p.Kill();}catch{}
                throw interruption;
            }
            Require(InputTime()==input,"Local input detected. Stopped.");
            Require(read.Wait(1500)&&p.ExitCode==0,"Manager unavailable.");
            Decision d=json.Deserialize<Decision>(read.Result);
            Require(d!=null,"Invalid manager response.");
            if(!String.IsNullOrEmpty(d.error))throw new Halt(d.error);
            return d;
        }
    }
    bool Review(Item item){
        if(Navigation(item.name))return true;
        return (bool)Invoke(new Func<bool>(()=>{
            if(cancelled)return false;
            if(MessageBox.Show(this,"Click this control once in the selected window?\n\n"+item.name,
                "Review PC action",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return false;
            if(Pid(target.hwnd)!=target.pid||!SetForegroundWindow(target.hwnd))return false;
            return GetCursorPos(out cursor);
        }));
    }
    static string Signature(List<Item> list){
        return String.Join("\n",list.Select(i=>i.kind+":"+i.name+" "+i.bounds.ToString()));
    }
    void Operate(){
        string dir=Path.Combine(Path.GetTempPath(),"Jarvis-steps-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,"manager.py");
        Directory.CreateDirectory(dir);
        try{
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("manager.py"))
            using(var dest=new FileStream(file,FileMode.CreateNew,FileAccess.Write))src.CopyTo(dest);
            Thread.Sleep(450);
            bool canType=content.Length>0;
            for(int turn=0;turn<=8;turn++){
                var items=Observe(canType);
                Require(items.Count>0||history.Count>0,"No accessible buttons or empty fields in this window.");
                Log("Step "+(turn+1)+" • "+items.Count+" controls • "+provider+"…");
                var d=Choose(items,dir,canType);
                Check();
                if(d.action=="stop"||d.action=="done"){
                    Log((d.action=="done"?"Manager finished • ":"Paused • ")+d.message);
                    return;
                }
                Require(turn<8&&d.id>0&&d.id<=items.Count,"Stopped at the session limit or invalid target.");
                var selected=items[d.id-1];
                bool typing=d.action=="type";
                Require((typing&&canType&&selected.kind=="edit")||(d.action=="click"&&selected.kind=="button"),"Invalid action.");
                string entry=(typing?"typed and verified • ":"clicked • ")+selected.name;
                Require(!history.Contains(entry),"Repeated action blocked.");
                if(!typing)Require(Review(selected),"Action declined.");
                var current=Observe(canType);
                Require(Signature(items)==Signature(current)&&selected.Matches(current[d.id-1]),"Screen changed. Input stopped.");
                if(typing){
                    TypeText(selected);canType=false;
                }else{
                    ClickTarget(selected);
                    bool changed=false;
                    for(int n=0;n<6;n++){
                        if(Signature(Observe(canType))!=Signature(items)){changed=true;break;}
                        Thread.Sleep(180);
                    }
                    Require(changed,"Click sent. No visible control change detected. No repeat.");
                }
                history.Add(entry);Log(entry);
            }
        }finally{
            try{File.Delete(file);Directory.Delete(dir);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    async Task BeginSession(){
        if(running)return;
        target=windows.SelectedItem as Target;
        task=goal.Text.Trim();content=write.Text;provider=engine.SelectedIndex==1?"gemini":"chatgpt";
        progress.Clear();history.Clear();
        if(target==null||task.Length==0||content.Any(Char.IsControl)){Log("Select a window and enter a goal. Only single-line text is allowed.");return;}
        if(!RegisterHotKey(Handle,Hotkey,0,27)){Log("Escape key unavailable. Close other PC sessions.");return;}
        bool canSelect=engine.Enabled;
        running=true;cancelled=false;
        windows.Enabled=engine.Enabled=refresh.Enabled=goal.Enabled=write.Enabled=start.Enabled=false;stop.Enabled=true;
        try{
            Require(Pid(target.hwnd)==target.pid,"Window closed.");
            using(var proc=Process.GetProcessById((int)target.pid)){
                Require(!Regex.IsMatch(proc.ProcessName,@"(?i)^(powershell(_ise)?|cmd|pwsh|windowsterminal|conhost|regedit|mmc|credentialui|taskmgr|admin|consent|logonui|mstsc|wt)$"),"System or console window blocked.");
            }
            Require(SetForegroundWindow(target.hwnd)&&GetCursorPos(out cursor),"Cannot focus window. Restore it first.");
            await Task.Run((Action)Operate);
        }catch(Halt e){Log(e.Message);}
        catch(Exception ex){Log("Stopped safely • "+ex.GetType().Name);}
        finally{
            UnregisterHotKey(Handle,Hotkey);
            running=false;stop.Enabled=false;engine.Enabled=canSelect;
            windows.Enabled=refresh.Enabled=goal.Enabled=write.Enabled=start.Enabled=true;
        }
    }
}
