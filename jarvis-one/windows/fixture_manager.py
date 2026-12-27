"""Scripted decisions used only for isolated desktop tests without sign-in."""
import json
import sys

state=json.load(sys.stdin.buffer)
turn=state["completed_steps"]
act, name, n="click","Next",0
if turn in (8,11):
    act,n="switch",2 if turn==8 else 1
elif turn==9:
    act,name="type","Example"
elif turn in (10,12):
    name="Review"
elif turn==13:
    if "New batch ready" in state["screen_text"]:
        print(json.dumps({"action":"stop","id":0,"message":"Watch change verified"}))
        sys.exit(0)
    act="done"
if act in ("click","type"):
    n=next((c["id"] for c in state["controls"] if c["label"]==name),0)
if act!="done" and not n:
    print(json.dumps({"error":"Expected test control missing: "+name}))
else:
    print(json.dumps({"id":n,"action":act,"message":"Test fixture"}))
