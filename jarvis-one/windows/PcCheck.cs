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
        using(var pc=new PcSession(args[0],"chatgpt"))
        using(var demo=new Form{Text="Jarvis Test • isolated",ClientSize=new Size(440,235),StartPosition=FormStartPosition.CenterScreen,BackColor=Color.White}){
            var info=new Label{Text="Jarvis PC Control • Test only",Bounds=new Rectangle(30,15,385,45),Font=new Font("Segoe UI",13)};
            var next=new Button{Text="Next",Bounds=new Rectangle(45,92,140,46)};
            var box=new TextBox{AccessibleName="Example",Visible=false,Bounds=new Rectangle(30,90,370,42),Font=new Font("Segoe UI",14)};
            var review=new Button{Text="Review",Visible=false,Enabled=false,Bounds=new Rectangle(45,151,140,42)};
            var back=new Button{Text="Back",Visible=false,Bounds=new Rectangle(238,151,110,42)};
            demo.Controls.AddRange(new Control[]{info,next,box,review,back});
            bool first=false,last=false;
            int keys=0;
            next.Click+=(s,e)=>{first=true;next.Visible=false;box.Visible=true;review.Visible=true; info.Text="Enter sample text";};
            box.KeyPress+=(s,e)=>{keys++;};
            box.TextChanged+=(s,e)=>{review.Enabled=box.Text=="Jarvis 5284";};
            review.Click+=(s,e)=>{last=true;review.Visible=false;back.Visible=true;info.Text="Review complete";};
            pc.progress.TextChanged+=(s,e)=>{Console.WriteLine(pc.progress.Lines.Length>1?pc.progress.Lines[pc.progress.Lines.Length-2]:"");};
            pc.Shown+=async(s,e)=>{
                try{
                    demo.Show();
                    demo.Activate();
                    await Task.Delay(650);
                    pc.windows.Items.Clear();
                    pc.windows.Items.Add(new Target{hwnd=demo.Handle,pid=Pid(demo.Handle),title=demo.Text});
                    pc.windows.SelectedIndex=0;
                    pc.goal.Text="Click Next, type the supplied local text in the Example field, click Review, then finish. Do not click Back.";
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
                        await pc.BeginSession();
                        Console.WriteLine("next={0} typed={1} keypresses={2} review={3} history={4}",first,box.Text=="Jarvis 5284",keys,last,pc.history.Count);
                        if(first&&last&&keys==11&&box.Text=="Jarvis 5284"&&pc.history.Count==3&&pc.progress.Text.Contains("Manager finished"))code=0;
                    }
                }catch(Exception err){Console.WriteLine(err.GetType().Name+" "+err.Message);}
                finally{pc.Close();}
            };
            Application.Run(pc);
        }
        return code;
    }
}
