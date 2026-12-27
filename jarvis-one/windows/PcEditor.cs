using System;
using System.Drawing;
using System.Windows.Forms;

// Standalone fixture in a second process. No network and no filesystem writes.
static class EditorCheck {
    [STAThread] public static int Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        int keys=0;
        bool reviewed=false;
        using(var form=new Form{Text="Jarvis Editor",ClientSize=new Size(435,225),StartPosition=FormStartPosition.CenterScreen,BackColor=Color.White}){
            var info=new Label{Text="Test editor",Bounds=new Rectangle(25,15,375,44),Font=new Font("Segoe UI",13)};
            var box=new TextBox{AccessibleName="Example",Bounds=new Rectangle(25,80,380,40),Font=new Font("Segoe UI",14)};
            var review=new Button{Text="Review",Enabled=false,Bounds=new Rectangle(25,140,130,46)};
            var back=new Button{Text="Back",Visible=false,Bounds=new Rectangle(240,140,130,46)};
            form.Controls.AddRange(new Control[]{info,box,review,back});
            box.KeyPress+=(s,e)=>{keys++;};
            box.TextChanged+=(s,e)=>{review.Enabled=box.Text=="Jarvis 5284";};
            review.Click+=(s,e)=>{reviewed=review.Enabled;review.Visible=false;back.Visible=true;info.Text="Editor reviewed";};
            var timer=new Timer{Interval=450000};
            timer.Tick+=(s,e)=>form.Close();timer.Start();
            Application.Run(form);
            Console.WriteLine("editor reviewed={0} keypresses={1}",reviewed,keys);
            return reviewed&&keys==11?0:1;
        }
    }
}
