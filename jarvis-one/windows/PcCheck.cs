using System;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Text;

sealed partial class PcSession {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] public static int Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        int code=1;
        bool guard=args.Length>1&&args[1]=="guard";
        bool monitor=args.Length>1&&args[1]=="watch";
        using(var pc=new PcSession(args[0],"chatgpt"))
        using(var demo=new Form{Text="Jarvis Steps",ClientSize=new Size(440,235),StartPosition=FormStartPosition.CenterScreen,BackColor=Color.White}){
            var info=new Label{Text="Page 1 of 8",Bounds=new Rectangle(30,15,385,45),Font=new Font("Segoe UI",13)};
            var next=new Button{Text="Next",Bounds=new Rectangle(45,92,140,46)};
            var review=new Button{Text="Review",Visible=false,Bounds=new Rectangle(45,151,140,42)};
            var back=new Button{Text="Back",Visible=false,Bounds=new Rectangle(238,151,110,42)};
            demo.Controls.AddRange(new Control[]{info,next,review,back});
            bool first=false,last=false;
            int pages=0;
            Process editor=null;
            next.Click+=(s,e)=>{
                first=true;pages++;
                if(pages==8){next.Visible=false;review.Visible=true;info.Text="Pages complete";}
                else info.Text="Page "+(pages+1)+" of 8";
            };
            review.Click+=(s,e)=>{last=true;review.Visible=false;back.Visible=true;info.Text="Steps reviewed";};
            int wakeups=0;
            pc.progress.TextChanged+=async(s,e)=>{
                string line=pc.progress.Lines.Length>1?pc.progress.Lines[pc.progress.Lines.Length-2]:"";
                Console.WriteLine(line);
                if(monitor&&line.StartsWith("Waiting for a screen change")){
                    await Task.Delay(1600);
                    info.Text="New batch ready";wakeups++;
                }
            };
            pc.Shown+=async(s,e)=>{
                try{
                    if(!guard){
                        editor=Process.Start(new ProcessStartInfo(args[2]){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true});
                        editor.WaitForInputIdle(4000);
                        for(int i=0;i<40&&editor.MainWindowHandle==IntPtr.Zero;i++){await Task.Delay(100);editor.Refresh();}
                        Require(editor.MainWindowHandle!=IntPtr.Zero,"Editor did not open.");
                    }
                    demo.Show();demo.Activate();await Task.Delay(650);
                    pc.windows.Items.Clear();
                    pc.windows.Items.Add(new Target{hwnd=demo.Handle,pid=Pid(demo.Handle),title=demo.Text},true);
                    if(!guard)pc.windows.Items.Add(new Target{hwnd=editor.MainWindowHandle,pid=(uint)editor.Id,title="Jarvis Editor"},true);
                    pc.windows.SelectedIndex=0;pc.watch.Checked=monitor;
                    pc.goal.Text="In Jarvis Steps click Next on every page until Review appears. Then switch to Jarvis Editor, type the supplied text in Example and click Review in Editor. When Editor shows Back switch to Jarvis Steps and click Review there too. Finish when both show Back. Never click Back.";
                    pc.write.Text="Jarvis 5284";
                    if(guard){
                        pc.target=(Target)pc.windows.SelectedItem;
                        Point start;
                        GetCursorPos(out start);pc.cursor=start;
                        var items=await Task.Run(()=>pc.Observe(true));
                        if(items.Count==0)throw new Exception("missing test button");
                        next.Enabled=false;
                        await Task.Delay(150);
                        try{await Task.Run(()=>pc.ClickTarget(items[0]));throw new Exception("stale action");}
                        catch(Halt){Console.WriteLine("disabled control refused");}
                        next.Enabled=true;
                        pc.Activate();
                        await Task.Delay(250);
                        try{await Task.Run(()=>pc.ClickTarget(items[0]));throw new Exception("focus guard");}
                        catch(Halt){Console.WriteLine("wrong foreground refused");}
                        pc.cancelled=true;
                        try{pc.Check();throw new Exception("cancel guard");}
                        catch(Halt){Console.WriteLine("cancel refused");}
                        code=first?2:0;
                    }else{
                        var expire=new Timer{Interval=400000};
                        expire.Tick+=(a,b)=>pc.CancelRun();expire.Start();
                        await pc.BeginSession();
                        expire.Stop();
                        Console.WriteLine("pages={0} final review={1} history={2}",pages,last,pc.history.Count);
                        if(pages==8&&first&&last&&pc.stepCount==13&&pc.progress.Text.Contains("Manager finished")&&
                            (!monitor||(wakeups==1&&pc.progress.Text.Contains("Watch change verified"))))code=0;
                    }
                }catch(Exception err){Console.WriteLine(err.GetType().Name+" "+err.Message);}
                finally{
                    if(editor!=null){
                        if(!editor.HasExited)editor.CloseMainWindow();
                        if(editor.WaitForExit(4000)){
                            Console.WriteLine(editor.StandardOutput.ReadToEnd());
                            if(editor.ExitCode!=0)code=1;
                        }else code=1;
                        editor.Dispose();
                    }
                    pc.Close();
                }
            };
            Application.Run(pc);
        }
        return code;
    }
}
