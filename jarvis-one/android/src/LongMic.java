package in.omega.jarvis.one;

import android.Manifest;
import android.content.*;
import android.content.pm.PackageManager;
import android.media.*;
import android.media.audiofx.*;
import android.os.*;
import android.speech.*;
import android.widget.*;
import android.app.AlertDialog;
import java.util.*;
import java.io.*;

final class LongMic {
    final Main app;
    final Handler ui=new Handler(Looper.getMainLooper());
    volatile int generation;
    volatile boolean running;
    boolean training,pendingTraining,local,dictation;
    AudioFocusRequest focus;
    int failures,round;
    SpeechRecognizer service;
    ParcelFileDescriptor reader,writer;
    VoiceShape.Samples owner;
    String hint="";
    LongMic(Main parent){app=parent;}
    void startCommands(){
        dictation=false;
        if(!app.getPreferences(0).getBoolean("longNotice",false)){
            new AlertDialog.Builder(app).setMessage("लगातार कमांड सुनें? Jarvis बोलकर शुरू करें। सिस्टम आवाज़ ऑनलाइन भेज सकता है। Stop से रोकें।")
             .setNegativeButton("रद्द",null).setPositiveButton("शुरू करें",(d,i)->{
                app.getPreferences(0).edit().putBoolean("longNotice",true).apply();start(false);
             }).show();
        }else start(false);
    }
    void choose(){
        if(running){stop();return;}
        boolean capable=Build.VERSION.SDK_INT>=33&&SpeechRecognizer.isOnDeviceRecognitionAvailable(app);
        String[] items={"लगातार कमांड सुनें","एक बार बोलें","अपनी आवाज़ का नमूना दें","नमूना हटाएँ","लंबा डिक्टेशन · केवल लिखें"};
        new AlertDialog.Builder(app).setTitle("Voice · "+(capable?"On device":"System"))
          .setItems(items,(d,i)->{
            if(i==1){app.listen();return;}
            if(i==3){owner=null;message("नमूना हटा दिया।");return;}
            if(i==2&&owner!=null&&owner.count>=3){message("3 नमूने मौजूद हैं। बदलने के लिए पहले हटाएँ।");return;}
            if(i==2&&!capable){message("नमूने के लिए Android 13+ और ऑन-डिवाइस पहचान चाहिए।");return;}
            dictation=i==4;
            String info=i==2?"शांत जगह में 5 सेकंड बोलें। केवल आवाज़ के गुण इस सत्र में रहेंगे।":
             (dictation?"बोलते रहें। वाक्य जुड़ते जाएँगे। Stop के बाद जाँचकर भेजें। ":"ऐप खुला रहने तक सुनेंगे। कमांड के पहले Jarvis बोलें। बाकी बातें ड्राफ़्ट में रहेंगी। Stop से बंद करें। ")+
             (capable?"स्थानीय पहचान का इस्तेमाल होगा।":"फ़ोन की पहचान सेवा आवाज़ ऑनलाइन भेज सकती है। आवाज़ मिलान उपलब्ध नहीं है।");
            new AlertDialog.Builder(app).setTitle(items[i]).setMessage(info)
             .setNegativeButton("रद्द",null).setPositiveButton("शुरू करें",(x,w)->start(i==2)).show();
          }).show();
    }
    void message(String s){app.micStatus.setVisibility(android.view.View.VISIBLE);app.micStatus.setText(s);}
    void start(boolean enroll){
        if(app.checkSelfPermission(Manifest.permission.RECORD_AUDIO)!=PackageManager.PERMISSION_GRANTED){
            pendingTraining=enroll;
            app.requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO},47);return;
        }
        if(running)return;
        local=Build.VERSION.SDK_INT>=33&&SpeechRecognizer.isOnDeviceRecognitionAvailable(app);
        if(!local&&!SpeechRecognizer.isRecognitionAvailable(app)){message("फ़ोन की स्पीच सेवा उपलब्ध नहीं है।");return;}
        if(enroll&&!local){message("ऑन-डिवाइस पहचान चाहिए।");return;}
        AudioManager audio=app.getSystemService(AudioManager.class);
        focus=new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK)
            .setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ASSISTANT).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build())
            .setOnAudioFocusChangeListener(change->{if(change==AudioManager.AUDIOFOCUS_LOSS&&running)stop();}).build();
        try{audio.requestAudioFocus(focus);}catch(RuntimeException ignored){}
        training=enroll;failures=0;generation++;running=true;
        app.voiceButton.setText("■ Stop");app.micButton.setText("Stop");
        begin(generation);
    }
    void begin(int id){
        if(!running||id!=generation)return;
        if((!app.send.isEnabled()&&app.draft.isEmpty())||(app.speech!=null&&app.speech.isSpeaking()&&dictation)){
            ui.postDelayed(()->begin(id),400);return;
        }
        if(!training&&!dictation&&app.input.getText().length()>0){
            message("ड्राफ़्ट तैयार है। भेजें या साफ़ करें।");
            ui.postDelayed(()->begin(id),600);return;
        }
        hint="";
        message(training?"अपनी आवाज़ में 5 सेकंड बोलें…":dictation?"● डिक्टेशन जारी है · Stop से रोकें":"● सुन रहा हूँ · Jarvis बोलकर शुरू करें");
        if(local)new Thread(()->capture(id),"JarvisAudio").start();
        else recognize(id,null);
    }
    void capture(int id){
        AudioRecord record=null;NoiseSuppressor ns=null;AcousticEchoCanceler aec=null;
        short[] samples=new short[16000*(training?6:18)];
        int count=0;
        try{
            int size=AudioRecord.getMinBufferSize(16000,AudioFormat.CHANNEL_IN_MONO,AudioFormat.ENCODING_PCM_16BIT);
            if(size<=0)throw new IOException();
            record=new AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION,16000,AudioFormat.CHANNEL_IN_MONO,AudioFormat.ENCODING_PCM_16BIT,Math.max(size*2,6400));
            if(record.getState()!=AudioRecord.STATE_INITIALIZED)throw new IOException();
            try{
                if(NoiseSuppressor.isAvailable()){ns=NoiseSuppressor.create(record.getAudioSessionId());if(ns!=null)ns.setEnabled(true);}
                if(AcousticEchoCanceler.isAvailable()){aec=AcousticEchoCanceler.create(record.getAudioSessionId());if(aec!=null)aec.setEnabled(true);}
            }catch(RuntimeException unavailable){}
            record.startRecording();
            VoiceShape detector=new VoiceShape();
            short[] block=new short[320],ring=new short[4800];
            int cursor=0,quiet=0,seen=0;
            long end=SystemClock.elapsedRealtime()+15000;
            while(running&&id==generation&&count+320<=samples.length){
                int n=record.read(block,0,block.length);
                if(n<=0)throw new IOException();
                boolean speech=detector.speech(block,n);
                if(count==0){
                    if(!speech){
                        for(int j=0;j<n;j++){ring[cursor]=block[j];cursor=(cursor+1)%ring.length;}
                        if(SystemClock.elapsedRealtime()>end)break;
                        continue;
                    }
                    for(int j=0;j<ring.length;j++)samples[count++]=ring[(j+cursor)%ring.length];
                }
                System.arraycopy(block,0,samples,count,n);count+=n;
                if(speech){quiet=0;seen+=n;}else quiet+=n;
                if(!training&&quiet>=(dictation?16000:9600))break;
            }
            if(!running||generation!=id)return;
            if(seen<3200){
                ui.post(()->{if(id==generation){if(training){stop();message("आवाज़ स्पष्ट नहीं थी।");}else begin(id);}});return;
            }
        }catch(Exception e){
            ui.post(()->{if(id==generation){stop();message("माइक उपलब्ध नहीं है। एक बार बोलें विकल्प आज़माएँ।");}});return;
        }finally{
            if(ns!=null)ns.release();if(aec!=null)aec.release();
            if(record!=null)record.release();
        }
        final double[] sample=training?VoiceShape.enroll(samples,count):owner!=null?VoiceShape.profile(samples,count):null;
        if(training){
            ui.post(()->{if(id==generation){stop();
                VoiceShape.Samples bank=owner==null?new VoiceShape.Samples():owner;
                if(bank.add(sample)){
                    owner=bank;message("इस सत्र में आवाज़ के नमूने "+bank.count+"/3 · अलग वाक्य से फिर जोड़ सकते हैं।");
                }else message("नमूना अस्पष्ट या अलग लगा। दोबारा बोलें।");
            }});return;
        }
        byte[] raw=new byte[count*2];
        for(int i=0;i<count;i++){raw[i*2]=(byte)samples[i];raw[2*i+1]=(byte)(samples[i]>>8);}
        ui.post(()->{if(id==generation){hint=owner==null?"":owner.match(sample);recognize(id,raw);}});
    }
    void recognize(int id,byte[] audio){
        if(id!=generation||!running)return;
        final int turn=++round;
        try{
            service=local?SpeechRecognizer.createOnDeviceSpeechRecognizer(app):SpeechRecognizer.createSpeechRecognizer(app);
            Intent intent=new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH)
                .putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL,RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
                .putExtra(RecognizerIntent.EXTRA_LANGUAGE,app.language.getSelectedItemPosition()==0?"hi-IN":"en-IN")
                .putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE,true)
                .putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS,true);
            if(audio!=null){
                message("समझ रहा हूँ… "+hint);
                ParcelFileDescriptor[] pair=ParcelFileDescriptor.createPipe();
                reader=pair[0];writer=pair[1];
                intent.putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE,reader)
                    .putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_CHANNEL_COUNT,1)
                    .putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_ENCODING,AudioFormat.ENCODING_PCM_16BIT)
                    .putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_SAMPLING_RATE,16000);
            }
            service.setRecognitionListener(new RecognitionListener(){
                boolean current(){return id==generation&&turn==round&&running;}
                public void onReadyForSpeech(Bundle b){}
                public void onBeginningOfSpeech(){}
                public void onRmsChanged(float f){}
                public void onBufferReceived(byte[] b){}
                public void onEndOfSpeech(){}
                public void onEvent(int i,Bundle b){}
                public void onPartialResults(Bundle b){
                    ArrayList<String> a=b.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION);
                    if(current()&&a!=null&&!a.isEmpty())message("● "+a.get(0));
                }
                public void onError(int code){
                    if(!current())return;
                    release();
                    if(code!=SpeechRecognizer.ERROR_NO_MATCH&&code!=SpeechRecognizer.ERROR_SPEECH_TIMEOUT)failures++;
                    if(code==SpeechRecognizer.ERROR_AUDIO||code==SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS||code==12||code==13){
                        stop();message("स्पीच सेवा या भाषा पैक जाँचें · "+code);return;
                    }
                    if(failures>0)message("● दोबारा जुड़ रहा हूँ · "+code);
                    failures=Math.min(6,failures);
                    ui.postDelayed(()->begin(id),Math.min(8000,250+failures*1200));
                }
                public void onResults(Bundle b){
                    if(!current())return;
                    ArrayList<String> a=b.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION);
                    release();failures=0;
                    if(a!=null&&!a.isEmpty())accept(a.get(0).trim());
                    ui.postDelayed(()->begin(id),280);
                }
            });
            service.startListening(intent);
            if(audio!=null){
                final ParcelFileDescriptor sink=writer;
                new Thread(()->{try(OutputStream out=new ParcelFileDescriptor.AutoCloseOutputStream(sink)){out.write(audio);}catch(IOException ignored){}},"JarvisPCM").start();
            }
            ui.postDelayed(()->{if(id==generation&&turn==round){release();failures=Math.min(6,failures+1);message("● स्पीच सेवा फिर शुरू कर रहा हूँ");ui.postDelayed(()->begin(id),failures*1000L);}},30000);
        }catch(Exception e){stop();message("लंबा सत्र उपलब्ध नहीं। एक बार बोलें विकल्प आज़माएँ।");}
    }
    void accept(String text){
        if(text.isEmpty())return;
        if(text.matches("(?i)(?:jarvis |जार्विस )?(?:माइक बंद करो|stop listening|stop mic)[।.!]?")){stop();return;}
        String cmd=text.replaceFirst("(?i)^(?:hey |हे )?(?:jarvis|जार्विस|जारविस)[,।! ]+","").trim();
        if(!dictation&&!text.equals(cmd)){
            if(cmd.matches("(?i)(stop|रुको|रुक जाओ|बस करो)[।.!]?")){app.halt("");return;}
            if(!app.draft.isEmpty()&&cmd.matches("(?i)(instead|बदलो) .+")&&(owner==null||hint.equals("आपसे मिलती आवाज़"))){
                app.halt(cmd.substring(cmd.indexOf(' ')+1));return;
            }
        }
        if(app.speech!=null&&app.speech.isSpeaking())return;
        if(!hint.isEmpty())app.note(hint+" · अनुमान",false);
        if(dictation){
            if(app.input.length()>0)app.input.append(" ");
            app.input.append(text);
            if(app.input.length()>=2300){stop();message("ड्राफ़्ट तैयार है। एक बार में 2400 अक्षर तक भेजें।");}
            return;
        }
        if(!app.send.isEnabled()||app.input.getText().length()!=0)return;
        if((!cmd.equals(text)||app.songDeadline>SystemClock.elapsedRealtime())&&(owner==null||hint.equals("आपसे मिलती आवाज़"))){
            app.ask(cmd);
        }else app.input.setText(text);
    }
    void release(){
        round++;
        if(service!=null){service.cancel();service.destroy();service=null;}
        try{if(reader!=null)reader.close();}catch(IOException ignored){}
        try{if(writer!=null)writer.close();}catch(IOException ignored){}
        reader=writer=null;
    }
    void stop(){
        if(focus!=null){app.getSystemService(AudioManager.class).abandonAudioFocusRequest(focus);focus=null;}
        running=false;generation++;ui.removeCallbacksAndMessages(null);release();
        app.voiceButton.setText("Voice");app.micButton.setText("माइक");app.micStatus.setVisibility(android.view.View.GONE);
    }
}
