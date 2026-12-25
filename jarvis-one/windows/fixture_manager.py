"""Deterministic test decisions for PcCheck.cs only. Not included in the app."""
import json
import sys

state = json.load(sys.stdin.buffer)
turn = len(state["history"])
action, name = [("click", "Next"), ("type", "Example"), ("click", "Review"), ("done", None)][turn]
target = next((c["id"] for c in state["controls"] if c["label"] == name), 0)
if action != "done" and not target:
    print(json.dumps({"error": "Expected test control is not visible: " + name}))
else:
    print(json.dumps({"id": target, "action": action, "message": "Test fixture"}))
