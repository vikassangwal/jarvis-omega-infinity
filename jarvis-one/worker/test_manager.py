import json
import os
import threading
import time
import unittest
import urllib.request
from unittest.mock import patch
import day_worker as w
import manager


class ManagerTests(unittest.TestCase):
    def setUp(self):
        self.db=w.Scheduler(":memory:")
        self.addCleanup(self.db.db.close)
        mode=patch.object(w,"desktop_manager",manager)
        mode.start()
        self.addCleanup(mode.stop)
        self.key=self.db.create(dict(kind="work",task="Prepare notes",minutes=60))["id"]

    def test_keyless_plan_and_terminal_state(self):
        with patch.object(manager,"answer",side_effect=[
          json.dumps(dict(action="finish",plan="Prepare",instruction="Answer",next_minutes=0)),
          "Report ready"]):
            self.db.tick()
            job=self.db.get(self.key)
            self.assertEqual(job["phase"],"finished")
            self.assertEqual(job["events"][-1]["text"],"Report ready")
            self.assertFalse(self.db.tick())
            self.db.action(self.key,"remove",{})

    def test_untrusted_action_cannot_run(self):
        with patch.object(manager,"answer",return_value=json.dumps(dict(
                action="publish",plan="post",instruction="Post",next_minutes=5))),patch.object(w,"web_text") as web:
            self.db.tick()
            self.assertFalse(web.called)
            job=self.db.get(self.key)
            self.assertEqual(job["phase"],"plan")
            self.assertEqual(job["attempts"],1)

    def test_manager_cannot_accelerate(self):
        with patch.object(manager,"answer",return_value=json.dumps(dict(
                action="wait",plan="wait",instruction="Later",next_minutes=1))):
            self.db.tick()
            self.assertGreaterEqual(self.db.get(self.key)["due"],int(time.time())+3599)

    def test_no_credentials_in_cli_environment(self):
        with patch.object(manager,"cli",return_value="codex"), patch.object(manager.subprocess,"run") as run, patch.dict(
                os.environ,{"MODEL_KEY":"test","OPENAI_API_KEY":"test","WORKER_TOKEN":"test"}):
            manager.invoke(["login","status"],"",10)
            allowed=run.call_args.kwargs["env"]
            self.assertFalse(set(allowed)&{"MODEL_KEY","OPENAI_API_KEY","WORKER_TOKEN"})

    def test_one_time_open(self):
        secret="internal-private-session-test"
        with w.server("127.0.0.1",0,self.db,secret) as srv:
            srv.ticket=b"once";srv.expires=time.monotonic()+5
            t=threading.Thread(target=srv.serve_forever,daemon=True);t.start()
            try:
                root="http://127.0.0.1:"+str(srv.server_port)
                def auth(origin):
                    req=urllib.request.Request(root+"/api/open",data=b"",headers={"X-Jarvis-Launch":"once","Origin":origin})
                    try:
                        with urllib.request.urlopen(req,timeout=4) as response:
                            return json.load(response)["token"]
                    except urllib.error.HTTPError as e:
                        e.close()
                        return e.code
                self.assertEqual(auth("https://other.example"),403)
                self.assertEqual(auth(root),secret)
                self.assertEqual(auth(root),401)
            finally:
                srv.shutdown()
                t.join(2)


class ControlTests(unittest.TestCase):
    def setUp(self):
        self.state=dict(goal="Open preview and type a value", history=[],
                        controls=[dict(id=2,label="Preview",kind="button"),
                                  dict(id=3,label="Entry",kind="edit")],local_text_available=True)

    def step(self,act,num,**extras):
        response=dict(action=act,id=num,message="Next",**extras)
        with patch.object(manager,"answer",return_value=json.dumps(response)):
            return manager.pc_step(self.state)

    def test_only_visible_id_and_matching_role(self):
        self.assertEqual(self.step("click",2)["action"],"click")
        self.assertEqual(self.step("type",3)["id"],3)
        for act,num in [("type",2),("click",3),("type",0),("click",7),("click",True),
                        ("run",2),("stop",2),("done",0),("submit",2),("click","2")]:
            with self.assertRaises(manager.NotReady):
                self.step(act,num)

    def test_no_arbitrary_input(self):
        for key in ["text","code","command","coordinates","url","keys"]:
            with self.assertRaises(manager.NotReady):
                self.step("type",3,**{key:"untrusted"})

    def test_stop_and_done(self):
        self.assertEqual(self.step("stop",0)["action"],"stop")
        self.state["history"]=["clicked Preview"]
        self.assertEqual(self.step("done",0)["action"],"done")

    def test_switch_stays_within_checked_windows(self):
        self.state.update(active_window=3,windows=[{"id":3},{"id":7}])
        self.assertEqual(self.step("switch",7)["id"],7)
        for n in (3,1,0,-1,"7",True):
            with self.assertRaises(manager.NotReady):
                self.step("switch",n)

    def test_later_step_and_wait(self):
        self.state.update(completed_steps=89,history=["W2 clicked Next"],local_text_available=False)
        self.assertEqual(self.step("click",2)["id"],2)
        self.assertEqual(self.step("wait",0)["id"],0)
        with self.assertRaises(manager.NotReady):
            self.step("wait",1)
        with self.assertRaises(manager.NotReady):
            self.step("type",3)
