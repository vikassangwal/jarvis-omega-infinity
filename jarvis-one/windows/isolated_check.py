"""Live Codex test using two local WinForms processes without taking foreground or sending OS input."""
import base64
import json
import os
from pathlib import Path
import subprocess
import sys
import time

APP = r"""
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$label=[Windows.Forms.Label]::new()
$button=[Windows.Forms.Button]::new()
$box=[Windows.Forms.TextBox]::new()
$script:page=1
$script:reviewed=$false
if($env:DEMO_NAME -eq 'Steps'){
    $label.Text='Page 1 of 8'
    $button.Text='Next'
    $button.Add_Click({
        if($button.Text -eq 'Next'){
            $script:page++
            $label.Text="Page $script:page of 8"
            if($script:page -eq 9){$label.Text='Pages complete'; $button.Text='Review'}
        } elseif($button.Text -eq 'Review'){
            $script:reviewed=$true; $label.Text='Steps reviewed'; $button.Text='Back'
        }
    })
} else {
    $label.Text='Test editor'
    $button.Text='Review'
    $button.Enabled=$false
    $box.AccessibleName='Example'
    $box.Add_TextChanged({$button.Enabled=($box.Text -eq 'Jarvis 5284')})
    $button.Add_Click({$script:reviewed=$true; $label.Text='Editor reviewed'; $button.Text='Back'})
}
while($true){
    $cmd=[Console]::ReadLine()
    if(!$cmd){break}
    if($cmd -eq 'click'){$button.PerformClick()}
    if($cmd -eq 'type'){$box.SelectedText='Jarvis 5284'}
    $controls=@()
    if($button.Enabled){$controls+=@{id=1;kind='button';label=$button.Text}}
    if($box.AccessibleName -and !$box.Text){$controls+=@{id=1;kind='edit';label=$box.AccessibleName}}
    $obj=@{screen_text=$label.Text;controls=$controls;reviewed=$script:reviewed;typed=($box.Text -eq 'Jarvis 5284')}
    [Console]::WriteLine(($obj | ConvertTo-Json -Compress -Depth 5))
}
"""

def main():
    start=time.monotonic()
    path=Path(os.environ["SYSTEMROOT"])/"System32/WindowsPowerShell/v1.0/powershell.exe"
    wc=base64.b64encode(APP.encode("utf-16-le")).decode()
    apps={}
    try:
        for n,name in enumerate(("Steps","Editor"),1):
            apps[n]=subprocess.Popen([str(path),"-NoProfile","-NonInteractive","-STA","-EncodedCommand",wc],
                env=dict(os.environ,DEMO_NAME=name),stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,
                text=True,creationflags=subprocess.CREATE_NO_WINDOW)
        def send(n,cmd):
            proc=apps[n]
            proc.stdin.write(cmd+"\n")
            proc.stdin.flush()
            return json.loads(proc.stdout.readline())
        history=[]
        active=1
        state=dict(goal="In Jarvis Steps click Next on every page until Review appears. Then switch to Jarvis Editor, type the supplied text in Example and click Review in Editor. When Editor shows Back switch to Jarvis Steps and click Review there too. Finish when both show Back. Never click Back.",
                   windows=[{"title":"Jarvis Steps","id":1},{"title":"Jarvis Editor","id":2}],
                   watch_changes=False,history=history)
        for turn in range(14):
            page=send(active,"observe")
            can_type=not send(2,"observe")["typed"]
            state.update(active_window=active,screen_text=page["screen_text"],controls=page["controls"],completed_steps=turn,local_text_available=can_type,lines_remaining=int(can_type))
            proc=subprocess.run([sys.executable,"-I","-B",str(Path(__file__).resolve().parent.parent / "worker" / "manager.py"),"--pc-step","chatgpt"],
                                input=json.dumps(state).encode(),capture_output=True,timeout=190)
            reply=json.loads(proc.stdout)
            if "error" in reply:raise RuntimeError(reply["error"])
            action,n=reply["action"],reply["id"]
            print(turn+1,"W"+str(active),page["screen_text"],action,n,round(time.monotonic()-start,1),flush=True)
            if action=="done":
                if turn!=13 or not send(1,"observe")["reviewed"] or not send(2,"observe")["reviewed"] or not send(2,"observe")["typed"]:
                    raise RuntimeError("Done without a verified result")
                print("PASS 13 actions / 2 WinForms processes / both reviews / live ChatGPT. No desktop input.")
                return
            if action=="switch":
                active=n
                line="switched to "+state["windows"][active-1]["title"]
            elif action in ("click","type"):
                if n!=1 or page["controls"][0]["label"]=="Back":raise RuntimeError("Invalid target")
                after=send(active,action)
                if after==page or (action=="type" and not after["typed"]):raise RuntimeError("No verified change")
                line=("clicked" if action=="click" else "typed and verified")+" • "+page["controls"][0]["label"]
            else:raise RuntimeError("Unexpected decision")
            history.append("W"+str(active)+" • "+line)
        raise RuntimeError("Test did not finish")
    finally:
        for proc in apps.values():
            proc.stdin.close()
            proc.wait(timeout=6)

if __name__=="__main__":
    main()
