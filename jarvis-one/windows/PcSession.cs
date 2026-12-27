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
    readonly CheckedListBox windows=new CheckedListBox{CheckOnClick=true,IntegralHeight=false,HorizontalScrollbar=true};
    readonly ComboBox engine=new ComboBox();
    readonly Button selectAll=new Button();
    readonly CheckBox watch=new CheckBox{Text="Watch changes"};
    readonly List<Target> scope=new List<Target>();
    readonly List<string> supplied=new List<string>();
    bool keepWatching;
    long stepCount;
    int typedCount;
    string visible="";
    readonly Queue<string> recent=new Queue<string>();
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
        Text="Jarvis One • PC Control";ClientSize=new Size(690,640);MinimumSize=new Size(625,635);
        StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(13,18,29);ForeColor=Color.White;
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(15),ColumnCount=2,RowCount=10};
        Controls.Add(grid);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));
        foreach(int h in new[]{30,104,30,40,30,58,36,74,44,0})
            grid.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        Action<Control,int,int,int> add=(c,x,y,n)=>{
            c.Dock=DockStyle.Fill;c.BackColor=Color.FromArgb(31,46,66);c.ForeColor=Color.White;
            if(c is Label)c.BackColor=BackColor;
            grid.Controls.Add(c,x,y);grid.SetColumnSpan(c,n);
        };
        Action<string,int> label=(s,r)=>add(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},0,r,2);
        label("1   /   काम के लिए ऐप चुनें   •   Choose one or more open windows",0);
        engine.DropDownStyle=ComboBoxStyle.DropDownList;
        add(windows,0,1,1);refresh.Text="Refresh";selectAll.Text="Select all";
        var box=new TableLayoutPanel{RowCount=2,ColumnCount=1};
        box.RowStyles.Add(new RowStyle(SizeType.Percent,50));box.RowStyles.Add(new RowStyle(SizeType.Percent,50));
        add(box,1,1,1);
        foreach(var b in new[]{refresh,selectAll}){b.Dock=DockStyle.Fill;box.Controls.Add(b);}
        selectAll.Click+=(s,e)=>{
            bool pick=windows.CheckedItems.Count<windows.Items.Count;
            for(int i=0;i<windows.Items.Count;i++)windows.SetItemChecked(i,pick);
        };
        label("2   /   क्या करना है?   •   Goal across the selected apps",2);
        goal.MaxLength=2000;add(goal,0,3,2);
        label("3   /   टाइप करने का टेक्स्ट   •   Optional, one line per empty field, in order",4);
        write.Multiline=true;write.ScrollBars=ScrollBars.Vertical;write.MaxLength=6000;add(write,0,5,2);
        engine.Items.AddRange(new object[]{"ChatGPT • Codex","Gemini • Google"});
        engine.SelectedIndex=fixedProvider=="gemini"?1:0;engine.Enabled=fixedProvider==null;
        add(engine,0,6,1);add(watch,1,6,1);
        label("Start shares your goal, selected titles, visible labels, short on-screen text and steps with the AI. Avoid private windows. Jarvis can change apps, click and type. Watch waits for screen changes after completion. Esc stops.",7);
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
            if(GetWindowText(h,s,200)>0 && !Sensitive(s.ToString()) && Allowed(p))
                windows.Items.Add(new Target{hwnd=h,pid=p,title=s.ToString()});
            return true;
        },IntPtr.Zero);
        windows.SelectedIndex=-1;
    }
    static bool Allowed(uint pid){
        try{
            using(var proc=Process.GetProcessById((int)pid)){
                return !Regex.IsMatch(proc.ProcessName,@"(?i)^(powershell(_ise)?|cmd|pwsh|windowsterminal|conhost|regedit|mmc|credentialui|taskmgr|admin|consent|logonui|mstsc|wt|keepass.*|1password|bitwarden|lastpass|lockapp|osK)$");
            }
        }catch{return false;}
    }
    static bool Present(Target w){
        return w!=null&&Pid(w.hwnd)==w.pid&&IsWindowVisible(w.hwnd)&&!IsIconic(w.hwnd);
    }
    void CancelRun(){cancelled=true;Log("Stopping…");}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && m.WParam.ToInt32()==Hotkey){CancelRun();return;}
        base.WndProc(ref m);
    }
    void Log(string text){
        if(InvokeRequired){BeginInvoke(new Action<string>(Log),text);return;}
        if(progress.TextLength>32000)progress.Text=progress.Text.Substring(16000);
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
    string ScreenLabel(string value){
        var label=Regex.Replace(value??"",@"\s+"," ").Trim();
        if(Sensitive(label)||Regex.IsMatch(label,@"(?i)(\S+@\S+|\b\d{6,}\b|https?://|[a-z0-9_-]{28,})"))return "";
        foreach(string valueTyped in supplied)
            if(valueTyped.Length<4?String.Equals(label,valueTyped,StringComparison.OrdinalIgnoreCase):label.IndexOf(valueTyped,StringComparison.OrdinalIgnoreCase)>=0)return "";
        return label;
    }
    List<Item> Observe(bool canType){
        Check();
        var header=new StringBuilder(200);
        Require(GetWindowText(target.hwnd,header,200)>0&&!Sensitive(header.ToString()),"Window title unavailable or private.");
        target.title=header.ToString();
        var root=AutomationElement.FromHandle(target.hwnd);
        var matches=root.FindAll(TreeScope.Descendants,new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit)));
        var result=new List<Item>();
        var context=new StringBuilder();
        foreach(AutomationElement e in matches){
            if(result.Count==120 && context.Length>=1000)break;
            try{
                var a=e.Current;
                if(!a.IsEnabled||a.IsOffscreen||a.IsPassword||a.ProcessId!=target.pid)continue;
                var b=a.BoundingRectangle;
                if(b.IsEmpty||b.Width<6||b.Height<6)continue;
                if(a.ControlType==ControlType.Text){
                    if(context.Length>=1000)continue;
                    var point=new Point((int)(b.X+b.Width/2),(int)(b.Y+b.Height/2));
                    if(GetAncestor(WindowFromPoint(point),2)!=target.hwnd)continue;
                    string label=ScreenLabel(a.Name);
                    if(label.Length>0 && label.Length<=180)context.AppendLine(label);
                    continue;
                }
                if(result.Count>=120)continue;
                bool edit=a.ControlType==ControlType.Edit;
                if(edit && (!canType || !Empty(e)))continue;
                string name=Regex.Replace(a.Name??"",@"\s+"," ").Trim();
                if((name!=""&&ScreenLabel(name)=="")||name.Length>86)continue;
                if(edit && name=="")name="Empty text field";
                if(!edit && (name.Length==0||Forbidden(name)||Regex.IsMatch(name,@"(?i)^(close|minimize|maximize|restore|system menu)$")))continue;
                var pt=new Point((int)(b.X+b.Width/2),(int)(b.Y+b.Height/2));
                if(GetAncestor(WindowFromPoint(pt),2)!=target.hwnd)continue;
                result.Add(new Item{element=e,name=name,kind=edit?"edit":"button",bounds=b,center=pt});
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}
        }
        Check();
        visible=context.ToString().Trim();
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
        var choices=scope.Select((w,i)=>new {id=i+1,title=ScreenLabel(w.title),available=Present(w)}).Where(w=>w.available).ToArray();
        var request=new {goal=task,active_window=scope.IndexOf(target)+1,windows=choices,screen_text=visible,
            controls=items.Select((x,i)=>new {id=i+1,kind=x.kind,label=x.name}).ToArray(),
            history=history.ToArray(),completed_steps=stepCount,local_text_available=canType,
            lines_remaining=supplied.Count-typedCount,watch_changes=keepWatching};
        var info=new ProcessStartInfo(python,"-I -B manager.py --pc-step "+provider){
            WorkingDirectory=script,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true};
        using(var p=Process.Start(info)){
            p.BeginErrorReadLine();
            var read=p.StandardOutput.ReadToEndAsync();
            byte[] raw=Encoding.UTF8.GetBytes(json.Serialize(request));
            if(raw.Length>500000){p.StandardInput.Close();throw new Halt("Choose fewer windows. Screen context is too large.");}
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
    void ActivateTarget(Target next){
        Check();
        Require(scope.Contains(next)&&next!=target&&Present(next)&&Allowed(next.pid),"That window is not available.");
        uint input=InputTime();
        Require(SetForegroundWindow(next.hwnd),"Windows would not switch. Stopped before input.");
        for(int i=0;i<20 && GetForegroundWindow()!=next.hwnd;i++)Thread.Sleep(35);
        Thread.Sleep(180);
        Require(InputTime()==input,"User input during switch. Stopped.");
        target=next;Check();
    }
    string Snapshot(List<Item> items){
        return (scope.IndexOf(target)+1)+"\n"+target.title+"\n"+Signature(items)+"\n"+visible;
    }
    void Record(string entry){
        stepCount++;
        if(history.Count>=24)history.RemoveAt(0);
        string line="W"+(scope.IndexOf(target)+1)+" • "+entry;
        history.Add(line);
        Log(line);
    }
    string BackgroundState(Target w){
        if(!Present(w))return "";
        try{
            var root=AutomationElement.FromHandle(w.hwnd);
            var names=root.FindAll(TreeScope.Descendants,new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text)));
            var b=new StringBuilder();
            foreach(AutomationElement e in names){
                if(b.Length>1400)break;
                if(e.Current.ProcessId==w.pid&&!e.Current.IsPassword&&e.Current.IsEnabled&&!e.Current.IsOffscreen)
                    b.AppendLine(ScreenLabel(e.Current.Name));
            }
            return b.ToString();
        }catch(ElementNotAvailableException){return "";}catch(InvalidOperationException){return "";}
    }
    void AwaitChange(string before,bool canType,bool newCycle){
        Log("Waiting for a screen change • Esc to stop");
        uint input=InputTime();
        var background=scope.Where(w=>w!=target&&Present(w)).ToDictionary(w=>w,w=>BackgroundState(w));
        while(true){
            Thread.Sleep(850);
            Check();
            Require(InputTime()==input,"User input detected. Stopped.");
            if(Snapshot(Observe(canType))!=before)break;
            Target updated=null;
            foreach(var pair in background){
                Check();
                if(Present(pair.Key)&&BackgroundState(pair.Key)!=pair.Value){updated=pair.Key;break;}
            }
            if(updated!=null){
                Require(InputTime()==input,"User input detected. Stopped.");
                ActivateTarget(updated);
                break;
            }
        }
        if(newCycle){history.Clear();recent.Clear();}
        Log("Change detected. Reading the active window…");
    }
    void Operate(){
        string dir=Path.Combine(Path.GetTempPath(),"Jarvis-steps-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,"manager.py");
        Directory.CreateDirectory(dir);
        try{
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("manager.py"))
            using(var dest=new FileStream(file,FileMode.CreateNew,FileAccess.Write))src.CopyTo(dest);
            Thread.Sleep(450);
            int stale=0;
            while(true){
                bool canType=typedCount<supplied.Count;
                var items=Observe(canType);
                string before=Snapshot(items);
                Log("Step "+(stepCount+1)+" • W"+(scope.IndexOf(target)+1)+" • "+items.Count+" controls • "+provider+"…");
                var d=Choose(items,dir,canType);
                Check();
                var current=Observe(canType);
                if(before!=Snapshot(current)){
                    Require(++stale<=3,"Screen kept changing. No input sent.");
                    Log("Page changed while planning. Reading again…");continue;
                }
                stale=0;
                if(d.action=="stop"||d.action=="done"||d.action=="wait"){
                    Require(d.id==0,"Invalid manager state.");
                    Log((d.action=="done"?"Manager finished • ":"Paused • ")+d.message);
                    if(d.action=="wait" || (d.action=="done"&&keepWatching)){
                        AwaitChange(before,canType,d.action=="done");continue;
                    }
                    return;
                }
                string attempt=before+"\n"+d.action+"/"+d.id;
                Require(recent.Count(x=>x==attempt)<2,"Repeated state and action. Stopped to avoid a loop.");
                recent.Enqueue(attempt);if(recent.Count>32)recent.Dequeue();
                if(d.action=="switch"){
                    Require(d.id>0&&d.id<=scope.Count,"Invalid window.");
                    ActivateTarget(scope[d.id-1]);
                    Record("switched to "+ScreenLabel(target.title));continue;
                }
                Require(d.id>0&&d.id<=items.Count,"Invalid target.");
                var selected=items[d.id-1];
                bool typing=d.action=="type";
                Require((typing&&canType&&selected.kind=="edit")||(d.action=="click"&&selected.kind=="button"),"Invalid action.");
                if(!typing)Require(Review(selected),"Action declined.");
                current=Observe(canType);
                Require(Snapshot(current)==before&&current.Count>=d.id&&selected.Matches(current[d.id-1]),"Screen changed. Input stopped.");
                if(typing){
                    content=supplied[typedCount];
                    TypeText(selected);
                    typedCount++;
                    Record("typed and verified • "+selected.name);
                }else{
                    ClickTarget(selected);
                    bool changed=false;
                    for(int n=0;n<12;n++){
                        if(Snapshot(Observe(canType))!=before){changed=true;break;}
                        Thread.Sleep(200);
                    }
                    Require(changed,"Click sent. No visible change detected. No repeat.");
                    Record("clicked • "+selected.name);
                }
            }
        }finally{
            try{File.Delete(file);Directory.Delete(dir);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    async Task BeginSession(){
        if(running)return;
        scope.Clear();scope.AddRange(windows.CheckedItems.Cast<Target>());
        target=scope.FirstOrDefault();
        task=goal.Text.Trim();provider=engine.SelectedIndex==1?"gemini":"chatgpt";
        supplied.Clear();supplied.AddRange(write.Lines.Where(x=>x.Length>0));
        typedCount=0;stepCount=0;keepWatching=watch.Checked;
        progress.Clear();history.Clear();recent.Clear();
        if(target==null||task.Length==0||supplied.Any(x=>x.Length>300||x.Any(Char.IsControl))){
            Log("Choose windows and enter a goal. Each text line can have up to 300 characters.");return;
        }
        if(!RegisterHotKey(Handle,Hotkey,0,27)){Log("Escape key unavailable. Close other PC sessions.");return;}
        bool canSelect=engine.Enabled;
        running=true;cancelled=false;
        windows.Enabled=engine.Enabled=refresh.Enabled=goal.Enabled=write.Enabled=start.Enabled=watch.Enabled=selectAll.Enabled=false;stop.Enabled=true;
        try{
            Require(scope.All(w=>Present(w)&&Allowed(w.pid)),"A selected window closed or is unavailable. Refresh.");
            Require(SetForegroundWindow(target.hwnd)&&GetCursorPos(out cursor),"Cannot focus window. Restore it first.");
            await Task.Run((Action)Operate);
        }catch(Halt e){Log(e.Message);}
        catch(Exception ex){Log("Stopped safely • "+ex.GetType().Name);}
        finally{
            UnregisterHotKey(Handle,Hotkey);
            running=false;stop.Enabled=false;engine.Enabled=canSelect;
            windows.Enabled=refresh.Enabled=goal.Enabled=write.Enabled=start.Enabled=watch.Enabled=selectAll.Enabled=true;
            content="";supplied.Clear();recent.Clear();visible="";
        }
    }
}
