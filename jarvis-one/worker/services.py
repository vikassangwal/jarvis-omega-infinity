"""Optional providers for the Python worker. Only explicit actions send content."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from urllib import request, parse
from uuid import uuid4

env=os.environ.get

class DenyRedirect(request.HTTPRedirectHandler):
    def redirect_request(self,*args):
        return None


def fetch(url, headers=None, body=None, limit=262144):
    req=request.Request(url,data=body,headers=headers or {})
    with request.build_opener(DenyRedirect).open(req,timeout=40) as reply:
        raw=reply.read(limit+1)
        if len(raw)>limit:
            raise ValueError("Provider payload too large")
        return raw


def capabilities():
    return dict(stock=bool(env("PEXELS_KEY")), speech=bool(env("GROQ_KEY")),
        sync=bool(env("SUPABASE_URL") and env("SUPABASE_KEY")),
        convert=bool(shutil.which("ffmpeg") and env("PEXELS_KEY")))


def transcribe(raw,mime):
    ext={"audio/mpeg":"mp3","audio/wav":"wav","audio/x-wav":"wav","audio/webm":"webm","audio/mp4":"m4a"}[mime]
    boundary=uuid4().hex
    body=(f'--{boundary}\r\nContent-Disposition: form-data; name="model"\r\n\r\nwhisper-large-v3-turbo\r\n'
          f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="speech.{ext}"\r\n'
          f'Content-Type: {mime}\r\n\r\n').encode()+raw+f'\r\n--{boundary}--\r\n'.encode()
    reply=fetch("https://api.groq.com/openai/v1/audio/transcriptions",
            {"Authorization":"Bearer "+os.environ["GROQ_KEY"],"Content-Type":"multipart/form-data; boundary="+boundary},body)
    return json.loads(reply)["text"]


def sync_report(j):
    host=parse.urlsplit(os.environ["SUPABASE_URL"])
    if host.scheme!="https" or not re.fullmatch(r"[a-z0-9-]+\.supabase\.co",host.netloc):
        raise ValueError("Invalid Supabase configuration")
    key=os.environ["SUPABASE_KEY"]
    headers={"apikey":key,"Content-Type":"application/json","Prefer":"resolution=merge-duplicates,return=minimal"}
    if key.startswith("eyJ"):
        headers["Authorization"]="Bearer "+key
    payload={"id":j["id"],"report":{k:j.get(k) for k in ("task","result","caption","events")}}
    fetch("https://"+host.netloc+"/rest/v1/jarvis_reports?on_conflict=id",headers,json.dumps(payload).encode())


def stock(j):
    query=parse.urlencode(dict(query=j["prompt"][:100],orientation="portrait",per_page=5))
    data=json.loads(fetch("https://api.pexels.com/v1/videos/search?"+query,
                         {"Authorization":os.environ["PEXELS_KEY"]}))
    for video in data["videos"]:
        if not video["url"].startswith("https://www.pexels.com/video/"):
            continue
        files=[v for v in video["video_files"] if v.get("file_type")=="video/mp4" and
               parse.urlsplit(v["link"]).netloc in {"videos.pexels.com","player.vimeo.com"} and v["link"].startswith("https://")]
        if files:
            best=min(files,key=lambda item:abs((item.get("width") or 0)-720))
            return dict(source=video["url"],creator=video["user"]["name"],clip=best["link"])
    raise ValueError("No footage found")


def render_vertical(source, target):
    # No shell or network input to the transcoder. The downloaded file is bounded.
    subprocess.run(["ffmpeg","-nostdin","-loglevel","error","-protocol_whitelist","file,pipe",
                    "-f","mov","-i",str(source),"-t","15","-vf",
                    "scale=720:1280:force_original_aspect_ratio=increase,crop=720:1280,fps=24",
                    "-an","-map_metadata","-1","-threads","2","-c:v","libx264","-pix_fmt","yuv420p",
                    "-movflags","+faststart","-preset","veryfast",str(target)],
                    timeout=150,check=True,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)


def convert(j):
    u=parse.urlsplit(j["clip"])
    if u.scheme!="https" or u.netloc not in {"videos.pexels.com","player.vimeo.com"}:
        raise ValueError("Unexpected media URL")
    with tempfile.TemporaryDirectory() as folder:
        source=Path(folder)/"source.mp4"
        mp4=Path(folder)/"preview.mp4"
        source.write_bytes(fetch(j["clip"],limit=32*1024*1024))
        render_vertical(source,mp4)
        if not 0<mp4.stat().st_size<=32*1024*1024:
            raise ValueError("Invalid video size")
        return mp4.read_bytes()


def dns_update():
    # Opt-in only. Keep the update token out of logs, URLs shown to users and the client.
    name=os.environ["DUCKDNS_SUBDOMAIN"]
    if not re.fullmatch(r"[a-z0-9-]{1,63}",name):
        return False
    params=parse.urlencode(dict(domains=name,token=os.environ["DUCKDNS_TOKEN"],ip=""))
    return fetch("https://www.duckdns.org/update?"+params,limit=128).strip()==b"OK"
