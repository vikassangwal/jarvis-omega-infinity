"""Run the embedded API and UI in-process. Do not start the microphone or PC actions."""
from pathlib import Path
import os
import sys

root = Path.cwd()
sys.path[:0] = [str(root/"src"), str(root/"vendor"), str(root/"addons")]
os.environ.update(OMEGA_STATE=str(root/"data"/"check"), JARVIS_HANDSFREE="0")
from fastapi.testclient import TestClient
from jarvis.api.main import app

client = TestClient(app,base_url="http://127.0.0.1:18781")
with client:
    check = client.get("/api/health")
    assert check.status_code == 200 and check.json()["service"] == "jarvis-omega-api"
    page = client.get("/dashboard/one.html")
    assert page.status_code == 200 and "Jarvis" in page.text
    print("Health and desktop dashboard passed.")
