import json
import os
import threading
import unittest
import urllib.error
import urllib.request
from unittest.mock import patch, Mock
import day_worker as w


class Checks(unittest.TestCase):
    def setUp(self):
        self.env = patch.dict(os.environ, dict(MODEL_BASE="https://model.example/v1", MODEL_ID="sample",
                                             MODEL_KEY="", SITE_HOSTS="www.example.com",
                                             IG_USER_ID="123", IG_TOKEN="example", RUNWAY_KEY="test"))
        self.env.start()
        self.addCleanup(self.env.stop)
        self.db = w.Scheduler(":memory:")
        self.addCleanup(self.db.db.close)

    def add(self, kind="work", **opts):
        self.key = self.db.create(dict(task="Generate an idea",kind=kind,**opts))["id"]
        return self.key

    def current(self):
        return self.db.get(self.key)

    def tick(self):
        self.db.save(dict(self.current(),due=0))
        self.assertTrue(self.db.tick())
        return self.current()

    def action(self, name, confirm=None):
        return self.db.action(self.key, name, {"confirm":confirm})

    def test_site_policy(self):
        for url in ["https://www.example.com@evil.org", "http://www.example.com",
                    "https://www.example.com:23/", "https://127.0.0.1/", "https://www.example.com.evil.org/"]:
            with self.assertRaises(w.Problem):
                w.site(url)
        with patch.object(w.socket, "getaddrinfo", return_value=[(None,None,None,None,("10.1.2.3",443))]):
            with self.assertRaises(w.Problem):
                w.web_text("https://www.example.com")

    def test_watch_and_resume(self):
        self.add("watch", url="https://www.example.com/")
        with patch.object(w, "ask", return_value="done") as ai, patch.object(w,"public_read",side_effect=[
                "", "<h1>Hello</h1><script>alert()</script>", "", "Hello", "", "New"]):
            self.assertEqual(self.tick()["result"], "done")
            self.assertEqual(ai.call_args.args[1], "Hello")
            self.assertEqual(self.tick()["note"], "Page unchanged")
            self.assertEqual(len(self.tick()["events"]), 2)
            self.assertEqual(ai.call_count, 2)
            self.assertEqual(ai.call_args.args[2], "done")
        self.action("pause")
        self.assertFalse(self.db.tick())
        self.assertEqual(self.action("resume")["phase"], "plan")
        self.action("stop")
        self.assertFalse(self.db.tick())
        self.action("remove")
        self.assertFalse(self.db.all())

    def test_delay_timeout_expiration(self):
        self.add()
        with patch.object(w, "ask", side_effect=TimeoutError):
            j = self.tick()
            self.assertEqual(j["attempts"], 1)
            self.assertGreaterEqual(j["due"],int(w.time.time())+59)
            self.assertFalse(self.db.tick())
        self.db.save(dict(j, ends=0))
        self.assertFalse(self.db.tick())
        self.assertEqual(self.current()["phase"], "expired")

    def test_stop_during_call(self):
        self.add()
        def stop(j):
            self.action("stop")
            return {"result":"stale"}, 12
        with patch.object(w, "step", side_effect=stop):
            self.assertEqual(self.tick()["phase"],"stopped")
            self.assertNotIn("result",self.current())

    def test_steps_in_order(self):
        self.add("reel")
        with patch.object(w,"ask",return_value='{"prompt":"clouds","caption":"rain"}'):
            self.assertEqual(self.tick()["phase"],"draft")
        self.assertFalse(self.db.tick())
        with self.assertRaises(w.Problem):
            self.action("render")
        self.action("render","render")
        with self.assertRaises(w.Problem):
            self.action("render","render")
        with patch.object(w, "api",side_effect=[
                {"id":"task-1"}, {"status":"RUNNING"}, {"status":"SUCCEEDED","output":["https://media.example/test.mp4"]},
                {"id":"234"}, {"status_code":"IN_PROGRESS"}, {"status_code":"FINISHED"}, {"id":"987"}]) as req:
            for phase in ["rendering","rendering","preview"]:
                self.assertEqual(self.tick()["phase"],phase)
            self.assertEqual(req.call_count,3)
            with self.assertRaises(w.Problem):
                self.action("publish","999")
            self.action("publish","123")
            with self.assertRaises(w.Problem):
                self.action("publish","123")
            for phase in ["processing","processing","publish","published"]:
                self.assertEqual(self.tick()["phase"],phase)
            self.assertTrue(req.call_args.args[0].endswith("/123/media_publish"))
            self.assertFalse(self.db.tick())
            self.assertEqual(self.current()["post"],"987")
            self.assertEqual(req.call_count,7)

    def test_no_retry_ambiguous_write(self):
        self.add("reel")
        self.db.save(dict(self.current(), phase="render",prompt="rain"))
        with patch.object(w,"api",side_effect=TimeoutError) as send:
            self.assertEqual(self.tick()["phase"],"review")
            self.assertFalse(self.db.tick())
            self.assertEqual(send.call_count,1)

    def test_restart_claims(self):
        a=self.add()
        self.db.save(dict(self.current(),busy=True))
        b=self.add("reel")
        self.db.save(dict(self.current(),busy=True,phase="publish"))
        with patch.object(w.sqlite3,"connect",return_value=self.db.db):
            recovered=w.Scheduler(":memory:")
            self.assertFalse(recovered.get(a)["busy"])
            self.assertEqual(recovered.get(b)["phase"],"review")

    def test_bad_job_and_robots(self):
        with self.assertRaises(w.Problem):
            self.add(minutes=1)
        with patch.object(w,"public_read",return_value="User-agent: *\nDisallow: /") as read:
            with self.assertRaises(w.Problem):
                w.web_text("https://www.example.com/")
            self.assertEqual(read.call_count,1)

    def test_http_server(self):
        token="test-only-temporary-secret"
        with w.server("127.0.0.1",0,self.db,token) as srv:
            thread=threading.Thread(target=srv.serve_forever,daemon=True)
            thread.start()
            try:
                url="http://127.0.0.1:%s/"%srv.server_port
                with urllib.request.urlopen(url,timeout=3) as r:
                    self.assertIn("Day jobs",r.read().decode())
                with self.assertRaises(urllib.error.HTTPError) as e:
                    urllib.request.urlopen(url+"api/jobs",timeout=3)
                self.assertEqual(e.exception.code,401)
                e.exception.close()
                def request(path, payload=None):
                    r=urllib.request.Request(url+"api/jobs"+path,
                        headers={"Authorization":"Bearer "+token,"Content-Type":"application/json"},
                        data=None if payload is None else json.dumps(payload).encode())
                    with urllib.request.urlopen(r,timeout=3) as response:
                        return json.load(response)
                key=request("",{"task":"task","kind":"work"})["id"]
                self.assertEqual(request("")["jobs"][0]["id"],key)
                self.assertEqual(request("/"+key+"/stop",{})["phase"],"stopped")
            finally:
                srv.shutdown()
                thread.join(3)


if __name__ == "__main__":
    unittest.main()
