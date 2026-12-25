import json
import os
import struct
import subprocess
import threading
import unittest
import urllib.error
import urllib.request
from unittest.mock import patch

import day_worker as w
import manager


def reply(text, code=0):
    return subprocess.CompletedProcess([], code, text, "")


class ProviderTests(unittest.TestCase):
    def setUp(self):
        manager.configure("gemini")
        self.addCleanup(manager.configure, "chatgpt")

    def test_google_oauth_stream(self):
        frames = [{"event": "init"}, {"event":"result","result":{"response":"done","status":"SUCCESS"}}]
        with patch.object(manager, "invoke", side_effect=[
            reply("Signed in (Google OAuth)"),
            reply("gemini-4-pro\ngemini-4-flash"),
            reply("\n".join(map(json.dumps, frames)))]) as run:
            self.assertEqual(manager.answer("Explain", {"input":"नमस्ते"}), "done")
            args, body, _ = run.call_args.args
            self.assertIn("gemini-4-flash", args)
            self.assertNotIn("नमस्ते", " ".join(args))
            self.assertIn("नमस्ते", json.loads(body)["message"]["content"])
            self.assertIn("command(*)",json.loads(args[args.index("--settings")+1])["permissions"]["deny"])
            self.assertNotIn("--dangerously-skip-permissions",args)

    def test_no_provider_fallback_or_leaking_provider_error(self):
        with patch.object(manager,"invoke",side_effect=[
            reply("Signed in (Google OAuth)"),reply("Eligibility check failed. Private details",1)]) as run:
            with self.assertRaisesRegex(manager.NotReady,"verification") as error:
                manager.answer("help",{})
            self.assertNotIn("Private",str(error.exception))
            self.assertEqual(run.call_count,2)

    def test_reject_non_google_login_and_non_gemini_models(self):
        for sequence in ([reply("API key")], [reply("Google OAuth"),reply("other-1")]):
            with patch.object(manager,"invoke",side_effect=sequence),self.assertRaises(manager.NotReady):
                manager.signed_in()

    def test_invalid_image_never_starts_ocr(self):
        with patch.object(subprocess,"run") as run:
            for data in [b"no", b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR"+struct.pack(">II",20,99999)+bytes(12)]:
                with self.assertRaises(manager.NotReady):
                    manager.screen_text(data)
            run.assert_not_called()


class ScreenTests(unittest.TestCase):
    def setUp(self):
        self.key="unit-test-secret-for-jarvis"
        self.db=w.Scheduler(":memory:")
        self.addCleanup(self.db.db.close)
        self.srv=w.server("127.0.0.1",0,self.db,self.key)
        self.base="http://127.0.0.1:"+str(self.srv.server_port)
        threading.Thread(target=self.srv.serve_forever,daemon=True).start()
        self.addCleanup(self.srv.server_close)
        self.addCleanup(self.srv.shutdown)

    def post(self,name,body,origin=None,key=None):
        image=isinstance(body,bytes)
        req=urllib.request.Request(self.base+"/api/screen/"+name,
            data=body if image else json.dumps(body).encode(),
            headers={"Origin":origin or self.base, "Authorization":"Bearer "+(key or self.key),
                     "Content-Type":"image/png" if image else "application/json"})
        try:
            with urllib.request.urlopen(req,timeout=4) as f:
                return f.status,json.load(f)
        except urllib.error.HTTPError as error:
            error.close()
            return error.code,None

    def test_desktop_only_and_review(self):
        body={"text":"approved","question":"what now?"}
        self.assertEqual(self.post("explain",body)[0],403)
        with patch.object(w,"desktop_manager",manager),patch.object(manager,"explain",return_value="review") as ai:
            self.assertEqual(self.post("explain",body,key="invalid")[0],401)
            self.assertEqual(self.post("explain",body,origin="https://invalid.example")[0],403)
            self.assertEqual(self.post("explain",dict(body,text=" "))[0],400)
            self.assertEqual(self.post("explain",dict(body,text="x"*8001))[0],400)
            with self.srv.screen_lock:
                self.assertEqual(self.post("explain",body)[0],429)
            ai.assert_not_called()
            self.assertEqual(self.post("explain",body),(200,{"answer":"review"}))
            ai.assert_called_once_with("approved","what now?")
            self.assertFalse(self.db.all())

    def test_capture_does_not_call_manager(self):
        with patch.object(w,"desktop_manager",manager),patch.object(manager,"answer") as ai, \
                patch.object(manager,"screen_text",return_value="local text"):
            status,result=self.post("ocr",b"sample")
            if os.name=="nt":
                self.assertEqual((status,result),(200,{"text":"local text"}))
            else:
                self.assertEqual(status,400)
            ai.assert_not_called()
