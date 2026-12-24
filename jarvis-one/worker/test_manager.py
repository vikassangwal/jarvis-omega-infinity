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
