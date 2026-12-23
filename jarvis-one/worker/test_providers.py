from pathlib import Path
import os, shutil, subprocess, tempfile, unittest
from unittest.mock import patch
import services as s


class Providers(unittest.TestCase):
    def setUp(self):
        fake=patch.dict(os.environ,dict(PEXELS_KEY='example',SUPABASE_KEY='example',
            SUPABASE_URL='https://reports.supabase.co',GROQ_KEY='example',
            DUCKDNS_SUBDOMAIN='test-domain',DUCKDNS_TOKEN='example'))
        fake.start()
        self.addCleanup(fake.stop)

    def test_dns(self):
        with patch.object(s,'fetch',return_value=b'OK') as network:
            self.assertTrue(s.dns_update())
            self.assertTrue(network.call_args.args[0].startswith('https://www.duckdns.org/update?'))
            os.environ['DUCKDNS_SUBDOMAIN']='not a host'
            self.assertFalse(s.dns_update())
            self.assertEqual(network.call_count,1)

    def test_supabase(self):
        with patch.object(s,'fetch') as network:
            s.sync_report(dict(id='1',task='hello',events=[],secret='omitted'))
            url,headers,body=network.call_args.args
            self.assertNotIn(b'omitted',body)
            self.assertEqual(headers['apikey'],'example')
            self.assertIn('jarvis_reports',url)
            os.environ['SUPABASE_URL']='https://reports.supabase.co.evil.example'
            with self.assertRaises(ValueError):s.sync_report({'id':'1'})

    def test_speech(self):
        with patch.object(s,'fetch',return_value=b'{"text":"hello"}') as network:
            self.assertEqual(s.transcribe(b'test','audio/wav'),'hello')
            self.assertIn(b'whisper-large-v3-turbo',network.call_args.args[2])

    def test_media(self):
        fake=b'{"videos":[{"url":"https://www.pexels.com/video/1","user":{"name":"Jane"},"video_files":[{"file_type":"video/mp4","width":720,"link":"https://videos.pexels.com/video.mp4"}]}]}'
        with patch.object(s,'fetch',return_value=fake) as network:
            self.assertEqual(s.stock(dict(prompt='sky'))['creator'],'Jane')
            with self.assertRaises(ValueError):s.convert(dict(clip='https://other.example/video.mp4'))
            self.assertEqual(network.call_count,1)

    @unittest.skipUnless(shutil.which('ffmpeg'),'FFmpeg not installed')
    def test_vertical_video(self):
        with tempfile.TemporaryDirectory() as folder:
            a=Path(folder)/'a.mp4'
            b=Path(folder)/'b.mp4'
            subprocess.run(['ffmpeg','-nostdin','-loglevel','error','-f','lavfi','-i',
                'color=blue:size=320x240:rate=12','-t','1','-c:v','libx264',str(a)],check=True)
            s.render_vertical(a,b)
            result=subprocess.check_output(['ffprobe','-loglevel','error','-select_streams','v:0',
                '-show_entries','stream=width,height','-of','csv=p=0',str(b)])
            self.assertEqual(result.strip(),b'720,1280')


if __name__=='__main__':
    unittest.main()
