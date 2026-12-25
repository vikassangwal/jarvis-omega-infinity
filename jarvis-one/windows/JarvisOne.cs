using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Net;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Reflection;

[assembly: AssemblyTitle("Jarvis One")]
[assembly: AssemblyProduct("Jarvis One")]
[assembly: AssemblyVersion("3.5.0.0")]
[assembly: AssemblyInformationalVersion("3.5-beta")]

sealed class Jarvis : Form {
    const string Fcc = "http://127.0.0.1:8082/v1";
    const string DefaultModel = "claude-3-freecc-no-thinking/nvidia_nim/poolside/laguna-xs-2.1";
    static readonly Color Ink=Color.FromArgb(13,18,29), PanelBg=Color.FromArgb(27,36,53),
        Teal=Color.FromArgb(105,237,208), Hint=Color.FromArgb(170,192,218);
    readonly TextBox server=Box(Fcc), model=Box(DefaultModel), key=Box(""), entry=Box(""), worker=Box("http://127.0.0.1:8787");
    readonly RichTextBox history=new RichTextBox();
    readonly Button send=ActionButton("Send  ↵",true), cancel=ActionButton("Stop",false), fresh=ActionButton("New chat",false);
    readonly Label state=Caption("Ready · credentials stay in memory",10,Hint);
    readonly List<Dictionary<string,string>> turns=new List<Dictionary<string,string>>();
    HttpWebRequest active;
    static Label Caption(string t,float sz,Color c) {
        return new Label{Text=t,Font=new Font("Segoe UI",sz,sz>13?FontStyle.Bold:FontStyle.Regular),ForeColor=c,TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill,AutoEllipsis=true};
    }
    static TextBox Box(string t) {
        return new TextBox{Text=t,ForeColor=Color.White,BackColor=PanelBg,BorderStyle=BorderStyle.FixedSingle,Dock=DockStyle.Fill,Margin=new Padding(4,7,4,4)};
    }
    static Button ActionButton(string text,bool highlight) {
        Button b=new Button{Text=text,ForeColor=highlight?Ink:Color.White,BackColor=highlight?Teal:PanelBg,FlatStyle=FlatStyle.Flat,Dock=DockStyle.Fill,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0;return b;
    }
    Jarvis(){
        Text="Jarvis One   •   3.5 Beta"; BackColor=Ink; ForeColor=Color.White;
        Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;MinimumSize=new Size(660,590);
        ClientSize=new Size(820,690); StartPosition=FormStartPosition.CenterScreen;
        var grid=new TableLayoutPanel{ColumnCount=4,RowCount=9,Dock=DockStyle.Fill,Padding=new Padding(20,12,20,16)};
        Controls.Add(grid);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,104));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,106));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,114));
        foreach(int y in new[]{56,38,38,38,0,66,34,42,36})
            grid.RowStyles.Add(y==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,y));
        Action<Control,int,int,int> add=(c,x,y,w)=>{grid.Controls.Add(c,x,y);grid.SetColumnSpan(c,w);};
        add(Caption("J   /   Jarvis One",19,Teal),0,0,2);add(fresh,2,0,1);
        var desktop=ActionButton("PC Live",false);add(desktop,3,0,1);
        desktop.Click+=(s,e)=>LaunchDesktop();
        var choose=ActionButton("API  ▾",false);add(choose,0,1,1);add(server,1,1,3);
        choose.Click+=(s,e)=>Providers(choose);
        add(Caption("Model ID",10,Hint),0,2,1);add(model,1,2,3);
        key.UseSystemPasswordChar=true;add(Caption("API key",10,Hint),0,3,1);add(key,1,3,3);
        history.ReadOnly=true; history.BackColor=Ink;history.ForeColor=Color.White;
        history.DetectUrls=false;history.BorderStyle=BorderStyle.None;history.Dock=DockStyle.Fill;
        history.Font=new Font("Segoe UI",12);history.Margin=new Padding(6,14,6,10);
        add(history,0,4,4);
        entry.Multiline=true;entry.ScrollBars=ScrollBars.Vertical;entry.MaxLength=8000;
        add(entry,0,5,2);add(cancel,2,5,1);add(send,3,5,1);add(state,0,6,4);
        add(Caption("Worker URL",10,Hint),0,7,1);add(worker,1,7,1);
        var jobs=ActionButton("Day jobs ↗",false);add(jobs,2,7,1);
        var local=ActionButton("Run on PC",false);add(local,3,7,1);
        local.Click+=async(s,e)=>await StartLocal(local);
        var pilot=ActionButton("PC Control  •  माउस और कीबोर्ड",false);add(pilot,0,8,2);
        pilot.Click+=(s,e)=>{
            try{
                string activeManager=managerJob!=null&&!managerJob.HasExited?managerProvider:null;
                using(var pc=new PcSession(PythonExe(),activeManager))pc.ShowDialog(this);
            }catch{state.Text="PC Control needs Windows and Python 3.10+.";}
        };
        var manage=ActionButton("AI Manager ▾",false);add(manage,2,8,2);
        var choices=new ContextMenuStrip();
        choices.Items.Add("ChatGPT · Codex",null,async(s,e)=>await ChatManager(manage,false));
        choices.Items.Add("Gemini · Google",null,async(s,e)=>await ChatManager(manage,true));
        manage.Click+=async(s,e)=>{
            if(managerJob!=null&&!managerJob.HasExited)await ChatManager(manage,false);
            else choices.Show(manage,0,manage.Height);
        };
        manage.Disposed+=(s,e)=>choices.Dispose();
        jobs.Click+=(s,e)=>{try{Process.Start(new ProcessStartInfo(Endpoint(worker.Text).AbsoluteUri){UseShellExecute=true});}
            catch{state.Text="Check the worker URL and browser settings.";}}; 
        send.Click+=async(s,e)=>await Send();
        entry.KeyDown+=async(s,e)=>{if(e.KeyCode==Keys.Enter&&!e.Shift){e.SuppressKeyPress=true;await Send();}};
        cancel.Enabled=false;cancel.Click+=(s,e)=>Stop();
        FormClosing+=(s,e)=>{
            if(managerJob!=null&&!managerJob.HasExited&&e.CloseReason==CloseReason.UserClosing&&MessageBox.Show("Closing Jarvis stops the active manager. Close?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}
            if(localJob!=null&&!localJob.HasExited){
                if(e.CloseReason==CloseReason.UserClosing&&MessageBox.Show("Local jobs will pause. Close Jarvis?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}
                localJob.StandardInput.Close();
            }
            if(managerJob!=null&&!managerJob.HasExited)managerJob.StandardInput.Close();
            Stop();
        };
        fresh.Click+=(s,e)=>ResetChat();
        server.TextChanged+=(s,e)=>{key.Clear();ResetChat();};model.TextChanged+=(s,e)=>ResetChat();
        key.TextChanged+=(s,e)=>ResetChat();
        Shown+=(s,e)=>entry.Focus(); ResetChat();
    }
    Process localJob;
    string localToken="";
    async Task CheckFcc(Button source){
        if(active!=null)return;
        string oldServer=server.Text, oldModel=model.Text;
        string[] candidates={DefaultModel,"claude-haiku-5-5","claude-3-freecc-no-thinking/nvidia_nim/nvidia/nemotron-3.5-bolt-e4b"};
        string selected=null;
        source.Enabled=false;
        try{
            foreach(string id in candidates){
                if(server.Text!=oldServer||model.Text!=oldModel||active!=null||IsDisposed)return;
                state.Text="Checking a sample question on FCC · "+id;
                var request=Request(Fcc,"");request.Timeout=14000;request.ReadWriteTimeout=14000;
                try{
                    var sample=new List<Dictionary<string,string>>{Message("user","Return only the digits for 17+25.")};
                    string answer=await Task.Run(()=>Reply(request,id,sample));
                    if(System.Text.RegularExpressions.Regex.IsMatch(answer,@"(?<!\d)42(?!\d)")){selected=id;break;}
                }catch(WebException e){if(e.Response!=null)e.Response.Close();}
                catch(Exception){continue;}
            }
            if(IsDisposed||server.Text!=oldServer||model.Text!=oldModel||active!=null)return;
            if(selected==null){state.Text="No FCC model passed. Check the local gateway or use an HTTPS provider.";return;}
            if(MessageBox.Show("FCC answered the test question. Use "+selected+" for this chat? Switching models clears chat context and the current key.",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){
                key.Clear();server.Text=Fcc;model.Text=selected;
                state.Text="FCC verified · "+selected;
            }
        }finally{if(!IsDisposed)source.Enabled=true;}
    }
    void Providers(Button button){
        var menu=new ContextMenuStrip();
        string[][] choices={
            new []{"OpenRouter","https://openrouter.ai/api/v1","openrouter/free"},
            new []{"Groq","https://api.groq.com/openai/v1","openai/gpt-oss-20b"},
            new []{"Gemini","https://generativelanguage.googleapis.com/v1beta/openai","gemini-3.1-flash-lite"},
            new []{"Cloudflare AI","https://api.cloudflare.com/client/v4/accounts/ACCOUNT_ID/ai/v1","@cf/meta/llama-3.1-8b-instruct-fast"},
            new []{"Local FCC",Fcc,DefaultModel},
            new []{"Jarvis Cloud","", "jarvis"},
            new []{"Custom HTTPS","",""}
        };
        foreach(var item in choices){
            var choice=item;
            menu.Items.Add(choice[0],null,(s,e)=>{
                if(active!=null)return;
                string url=choice[1];
                if(choice[0]=="Jarvis Cloud"){
                    try{
                        var u=Endpoint(worker.Text);
                        if(u.Scheme!="https")throw new ArgumentException();
                        url=u.AbsoluteUri.TrimEnd('/')+"/v1";
                    }catch{state.Text="Set your HTTPS Cloudflare Worker URL first.";return;}
                }
                key.Clear();server.Text=url;model.Text=choice[2];ResetChat();
                if(url.Contains("ACCOUNT_ID")){server.Focus();server.Select(url.IndexOf("ACCOUNT_ID"),10);}
                else if(url=="")server.Focus();
                else key.Focus();
                state.Text=choice[0]+" · check model and free quota before sending.";
            });
        }
        menu.Items.Add("Check FCC · sample question",null,async(s,e)=>await CheckFcc(button));
        menu.Closed+=(s,e)=>{if(!IsDisposed)BeginInvoke(new Action(()=>menu.Dispose()));};
        menu.Show(button,0,button.Height);
    }
    static string PythonExe(){
        string home=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach(string root in new[]{Path.Combine(home,"Programs","Python"),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}){
            for(int v=15;v>=10;v--){
                string path=Path.Combine(root,"Python3"+v,"python.exe");
                if(File.Exists(path))return path;
            }
        }
        throw new FileNotFoundException("Python 3.10+ not found");
    }
    static Process LocalProcess(string api,string id,string key,string sites,string secret,bool test,bool manager=false,bool gemini=false){
        if(String.IsNullOrWhiteSpace(id))throw new ArgumentException();
        string python=PythonExe();
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisOne",manager?"LocalManager":"DayJobs");
        Directory.CreateDirectory(path);
        foreach(string file in new[]{"day_worker.py","index.html","services.py","manager.py","screen.ps1"}){
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(file))
            using(var target=new FileStream(Path.Combine(path,file),FileMode.Create,FileAccess.Write,FileShare.None))
                source.CopyTo(target);
        }
        var start=new ProcessStartInfo(python,manager?(gemini?"-I -B day_worker.py --gemini-desktop":"-I -B day_worker.py --chatgpt-desktop"):"-I -B day_worker.py --desktop"){
            UseShellExecute=false,WorkingDirectory=path,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        var vars=start.EnvironmentVariables;
        vars["WORKER_TOKEN"]=secret;
        vars["MODEL_BASE"]=Endpoint(api).AbsoluteUri.TrimEnd('/');
        vars["MODEL_ID"]=id;vars["MODEL_KEY"]=key;vars["SITE_HOSTS"]=sites;
        vars["HOST"]="127.0.0.1";vars["PORT"]=test?"0":"8787";
        vars["DB_PATH"]=test?":memory:":Path.Combine(path,"jobs.sqlite");
        var proc=Process.Start(start);
        proc.ErrorDataReceived+=(sender,e)=>{};proc.BeginErrorReadLine();
        return proc;
    }
    Process managerJob;
    string managerProvider;
    async Task ChatManager(Button button,bool gemini){
        string name=gemini?"Gemini":"ChatGPT";
        if(managerJob!=null&&!managerJob.HasExited){
            if(MessageBox.Show("Stop the active manager? The current request may finish.",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){
                managerJob.StandardInput.Close();
                state.Text="Stopping manager after the current request.";
            }
            return;
        }
        using(var dialog=new Form{Text=name+" Manager",ClientSize=new Size(560,242),Font=Font,BackColor=Ink,ForeColor=Color.White,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false}){
            var stack=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),RowCount=3,ColumnCount=1};
            dialog.Controls.Add(stack);
            stack.RowStyles.Add(new RowStyle(SizeType.Percent,100));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,42));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            stack.Controls.Add(Caption("Use "+(gemini?"Antigravity CLI with Google":"Codex with ChatGPT")+". Goals and selected page text go to "+name+". Screen text is sent after review. Previous jobs can resume. Keep Jarvis open. Enter allowed website hosts separated by commas, or leave blank.",10,Hint),0,0);
            var field=Box("");stack.Controls.Add(field,0,1);
            var go=ActionButton("Start with "+name+" login",true);stack.Controls.Add(go,0,2);
            go.DialogResult=DialogResult.OK;dialog.AcceptButton=go;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{
                button.Enabled=false;
                state.Text="Checking local "+name+" sign-in…";
                managerProvider=gemini?"gemini":"chatgpt";
                managerJob=LocalProcess(Fcc,name,"",field.Text.Trim(),Secret(),false,true,gemini);
                var job=managerJob;
                var line=await job.StandardOutput.ReadLineAsync();
                if(line==null||!line.StartsWith("Jarvis Day jobs listening on port ")){
                    state.Text=name+" sign-in unavailable";
                    var help=gemini?"Install Google Antigravity CLI. Run agy login, then agy models.":"Install the Codex CLI and sign in with ChatGPT first.";
                    if(line!=null && line.StartsWith("Google account verification"))help=line;
                    MessageBox.Show(this,help,name+" Manager",MessageBoxButtons.OK,MessageBoxIcon.Information);
                    return;
                }
                button.Text="Stop manager";
                state.Text="Manager runs while Jarvis is open · see browser";
                button.Enabled=true;
                await Task.Run(()=>job.WaitForExit());
                if(!IsDisposed){
                    button.Text="AI Manager ▾";
                    state.Text="Manager stopped. Saved jobs can resume on restart.";
                }
            }catch{if(!IsDisposed)state.Text="Check disk, CLI sign-in and Python 3.10+.";}
            finally{if(!IsDisposed)button.Enabled=true;}
        }
    }
    static string Secret(){
        byte[] bytes=new byte[32];
        using(var random=System.Security.Cryptography.RandomNumberGenerator.Create())random.GetBytes(bytes);
        return Convert.ToBase64String(bytes);
    }
    async Task StartLocal(Button button){
        bool running=localJob!=null&&!localJob.HasExited;
        using(Form dialog=new Form{Text=running?"Worker token":"Run Day jobs on this PC",ClientSize=new Size(540,206),
            Font=Font,BackColor=Ink,ForeColor=Color.White,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false}){
            var stack=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),RowCount=3,ColumnCount=1};
            dialog.Controls.Add(stack);
            stack.RowStyles.Add(new RowStyle(SizeType.Percent,100));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,42));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            stack.Controls.Add(Caption(running?"Copy this private worker token into the local Day jobs page. Keep Jarvis and this PC running. Do not share it.":
              "Use the current API and model. Paused schedules keep their original end time. Saved jobs resume on restart with this model. Enter allowed public site hosts, separated by commas, or leave blank.",10,Hint),0,0);
            var field=Box(running?localToken:"");field.ReadOnly=running;stack.Controls.Add(field,0,1);
            var go=ActionButton(running?"Open dashboard":"Start local worker",true);stack.Controls.Add(go,0,2);
            go.DialogResult=DialogResult.OK;dialog.AcceptButton=go;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{
                if(!running){
                    button.Enabled=false;
                    localToken=Secret();
                    localJob=LocalProcess(server.Text,model.Text.Trim(),key.Text.Trim(),field.Text.Trim(),localToken,false);
                    string line=await localJob.StandardOutput.ReadLineAsync();
                    if(line!="Jarvis Day jobs listening on port 8787")throw new IOException();
                    button.Enabled=true;button.Text="Token";
                    state.Text="Local jobs running · keep this app open";
                    worker.Text="http://127.0.0.1:8787";
                    await StartLocal(button);return;
                }
                Process.Start(new ProcessStartInfo("http://127.0.0.1:8787/"){UseShellExecute=true});
            }catch{state.Text="Check Python 3.10+, API base, disk and local port 8787.";}
            finally{button.Enabled=true;}
        }
    }
    static int CheckWorker(){
        try{
            string auth=Secret();
            using(var proc=LocalProcess(Fcc,DefaultModel,"","",auth,true)){
                try{
                    string line=proc.StandardOutput.ReadLine();
                    if(line==null)return 4;
                    string url="http://127.0.0.1:"+Int32.Parse(line.Substring(line.LastIndexOf(' ')+1));
                    using(var client=new WebClient()){
                        if(!client.DownloadString(url).Contains("Day jobs"))return 5;
                        client.Headers["Authorization"]="Bearer "+auth;
                        if(!client.DownloadString(url+"/api/jobs").Contains(DefaultModel))return 6;
                    }
                }finally{proc.StandardInput.Close();}
                return proc.WaitForExit(6000)?proc.ExitCode:7;
            }
        }catch{return 3;}
    }
    void ResetChat(){
        turns.Clear();history.Clear();Write("JARVIS","नमस्ते। अपना सवाल लिखें या Day jobs में काम तय करें।\n\nUse FCC locally or enter your own HTTPS API base ending in /v1. Shift + Enter adds a line.");
    }
    static string DesktopPath(){
        string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisOne");
        Directory.CreateDirectory(home);
        string path=Path.Combine(home,"Desktop-3.2");
        if(File.Exists(Path.Combine(path,".ready")))return path;
        string stage=Path.Combine(home,"setup-"+Guid.NewGuid().ToString("N").Substring(0,10));
        Directory.CreateDirectory(stage);
        using(var embedded=Assembly.GetExecutingAssembly().GetManifestResourceStream("Desktop.zip"))
        using(var archive=new System.IO.Compression.ZipArchive(embedded,System.IO.Compression.ZipArchiveMode.Read)){
            foreach(var item in archive.Entries){
                string file=Path.GetFullPath(Path.Combine(stage,item.FullName));
                if(!file.StartsWith(stage+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var input=item.Open())
                using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
            }
        }
        File.WriteAllText(Path.Combine(stage,".ready"),"3.2-beta");
        Directory.Move(stage,path);
        return path;
    }
    static Process OpenDesktop(string url,string id,string token,bool live,bool check){
        string python=PythonExe();
        string root=DesktopPath();
        if(check){
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("check_desktop.py"))
            using(var output=File.Create(Path.Combine(root,"check_desktop.py")))input.CopyTo(output);
        }
        var info=new ProcessStartInfo(python,check?"-I -B check_desktop.py":"-I -B run_omega.py"){
            WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=check};
        var vars=info.EnvironmentVariables;
        vars["ONE_PROVIDER"]="gateway";vars["ONE_ENGINE"]="off";
        vars["JARVIS_GATEWAY_URL"]=Endpoint(url).AbsoluteUri.TrimEnd('/');
        vars["JARVIS_GATEWAY_API_KEY"]=token;
        vars["ONE_MODEL"]=id;vars["JARVIS_GATEWAY_TIMEOUT_S"]="45";vars["OMEGA_PORT"]="18781";
        vars["JARVIS_HANDSFREE"]=live?"1":"0";
        vars["JARVIS_OMNI_DATA_DIR"]=Path.Combine(root,"data",check?"test":"studio");
        return Process.Start(info);
    }
    async void LaunchDesktop(){
        var choice=MessageBox.Show("Start Jarvis PC Live with microphone and screen preview? Choose No for the dashboard alone. Your selected model may receive prompts and screen context. Requires Python with desktop packages.",Text,MessageBoxButtons.YesNoCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2);
        if(choice==DialogResult.Cancel)return;
        string url=server.Text,id=model.Text.Trim(),token=key.Text.Trim();
        if(id.Length==0){state.Text="Enter a model ID first.";return;}
        state.Text="Starting the desktop companion…";
        try{
            using(var p=await Task.Run(()=>OpenDesktop(url,id,token,choice==DialogResult.Yes,false))){
                await Task.Delay(3600);
                if(p.HasExited&&p.ExitCode!=0)throw new IOException();
                state.Text="Desktop requested · check the browser or Python console.";
            }
        }catch{state.Text="Check disk, Python, desktop dependencies and the model endpoint.";}
    }
    void Write(string who,string text){
        if(history.TextLength>140000)history.Clear();
        history.SelectionStart=history.TextLength;history.SelectionColor=who=="JARVIS"?Teal:Hint;
        history.AppendText(who+"\n");history.SelectionColor=Color.White;history.AppendText(text+"\n\n");history.ScrollToCaret();
    }
    static Uri Endpoint(string raw){
        Uri u;
        if(!Uri.TryCreate(raw.Trim(),UriKind.Absolute,out u)||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||
           !(u.Scheme=="https"||(u.Scheme=="http"&&(u.Host=="127.0.0.1"||u.Host=="[::1]"))))
            throw new ArgumentException("Use HTTPS or a local loopback HTTP URL.");
        return u;
    }
    static Dictionary<string,string> Message(string role,string value){
        return new Dictionary<string,string>{{"role",role},{"content",value}};
    }
    static HttpWebRequest Request(string url,string token){
        var r=(HttpWebRequest)WebRequest.Create(Endpoint(url).AbsoluteUri.TrimEnd('/')+"/chat/completions");
        r.Method="POST";r.Timeout=65000;r.ReadWriteTimeout=65000;r.AllowAutoRedirect=false;
        r.ContentType="application/json; charset=utf-8";r.ServicePoint.Expect100Continue=false;
        if(token!="")r.Headers[HttpRequestHeader.Authorization]="Bearer "+token;
        return r;
    }
    static string Reply(HttpWebRequest req,string name,List<Dictionary<string,string>> messages){
        var json=new JavaScriptSerializer();
        var payload=Encoding.UTF8.GetBytes(json.Serialize(new{model=name,messages=messages,stream=false}));
        req.ContentLength=payload.Length;
        using(var stream=req.GetRequestStream())stream.Write(payload,0,payload.Length);
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var stream=res.GetResponseStream())
        using(var mem=new MemoryStream()){
            if(res.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
            int n;var buf=new byte[8192];
            while((n=stream.Read(buf,0,buf.Length))>0){
                if(mem.Length+n>1048576)throw new InvalidDataException();
                mem.Write(buf,0,n);
            }
            var answer=json.Deserialize<Completion>(Encoding.UTF8.GetString(mem.ToArray()));
            string text=answer.choices[0].message.content;
            if(String.IsNullOrWhiteSpace(text))throw new InvalidDataException();
            return text.Trim();
        }
    }
    public class Completion{ public Choice[] choices{get;set;} }
    public class Choice{ public Content message{get;set;} }
    public class Content{ public string content{get;set;} }
    void Stop(){if(active!=null)active.Abort();}
    async Task Send(){
        string q=entry.Text.Trim(),name=model.Text.Trim();
        if(server.Text.Contains("ACCOUNT_ID")){state.Text="Enter a Cloudflare Account ID first.";return;}
        if(active!=null||q.Length==0)return;
        if(name==""){state.Text="Enter a model ID.";return;}
        try{
            active=Request(server.Text,key.Text.Trim());
            var req=active;
            var context=new List<Dictionary<string,string>>(turns);context.Add(Message("user",q));
            send.Enabled=fresh.Enabled=key.Enabled=model.Enabled=server.Enabled=entry.Enabled=false;cancel.Enabled=true;
            state.Text="Waiting for "+name;
            string reply=await Task.Run(()=>Reply(req,name,context));
            Write("YOU",q);Write("JARVIS",reply);entry.Clear();
            turns.Add(Message("user",q));turns.Add(Message("assistant",reply.Substring(0,Math.Min(reply.Length,4000))));
            if(turns.Count>12)turns.RemoveRange(0,2);
            state.Text="Reply received · "+name;
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                state.Text=response!=null?"HTTP "+(int)response.StatusCode+" · Check model and key. For local FCC choose API > Check FCC.":"Request stopped · "+ex.Status;
            }
        }catch(ArgumentException){state.Text="Check URL or API key. Remote servers require HTTPS.";}
        catch{state.Text="Invalid reply. Expected OpenAI-compatible chat completions.";}
        finally{
            active=null;
            if(!IsDisposed){send.Enabled=fresh.Enabled=key.Enabled=model.Enabled=server.Enabled=entry.Enabled=true;cancel.Enabled=false;entry.Focus();}
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static int Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==1&&args[0]=="--check-worker")return CheckWorker();
        if(args.Length==1&&args[0]=="--check-desktop"){
            try{
                using(var p=OpenDesktop(Fcc,DefaultModel,"",false,true)){
                    p.WaitForExit();return p.ExitCode;
                }
            }catch{return 5;}
        }
        if(args.Length>0 && args[0]=="--check-model"){
            try{
                var turns=new List<Dictionary<string,string>>{Message("user","Return just the digits of 17+25.")};
                var reply=Reply(Request(Fcc,""),args.Length==2?args[1]:DefaultModel,turns);
                return reply.Contains("42")?0:2;
            }catch(WebException ex){return ex.Response is HttpWebResponse?(int)((HttpWebResponse)ex.Response).StatusCode:4;}
            catch{return 3;}
        }
        using(var app=new Jarvis()){
            if(args.Length==1 && args[0]=="--check-ui"){
                app.Opacity=0;app.ShowInTaskbar=false;
                app.Shown+=(s,e)=>app.BeginInvoke(new Action(()=>app.Close()));
            }
            Application.Run(app);
        }
        return 0;
    }
}
