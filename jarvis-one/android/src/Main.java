package in.omega.jarvis.one;

import android.app.*;
import android.os.*;
import android.content.*;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.view.*;
import android.widget.*;
import android.speech.*;
import android.speech.tts.*;
import android.text.InputType;
import java.net.*;
import java.io.*;
import java.security.*;
import java.security.cert.X509Certificate;
import javax.net.ssl.*;
import java.util.*;
import java.util.concurrent.*;
import org.json.JSONObject;

public final class Main extends Activity {
    LinearLayout chat, root;
    ScrollView scroll;
    EditText input;
    TextView status;
    Spinner language, voices;
    Button send,voiceButton,micButton;
    LongMic longMic;
    TextView micStatus;
    @Override public void onRequestPermissionsResult(int code,String[] permissions,int[] grants){
        super.onRequestPermissionsResult(code,permissions,grants);
        if(code==47&&grants.length>0&&grants[0]==android.content.pm.PackageManager.PERMISSION_GRANTED)longMic.start(longMic.pendingTraining);
        else if(code==47)longMic.message("माइक की अनुमति नहीं मिली।");
    }
    CheckBox read;
    TextToSpeech speech;
    ArrayList<Voice> options=new ArrayList<>();
    ExecutorService previews=Executors.newSingleThreadExecutor();
    volatile HttpsURLConnection chatConnection;
    volatile int turnId;
    String draft="",expert="";
    Button interrupt;
    void halt(String change){
        if(speech!=null)speech.stop();
        if(draft.isEmpty())return;
        turnId++;
        HttpsURLConnection old=chatConnection;
        if(old!=null)new Thread(old::disconnect).start();
        if(input.length()==0)input.setText(change.isEmpty()?draft:change);
        draft="";interrupt.setVisibility(View.GONE);send.setEnabled(true);
        status.setText("स्थानीय जवाब रोका · ड्राफ़्ट जाँचें");
    }
    ExecutorService tasks=Executors.newSingleThreadExecutor();
    volatile String token="",url="",pin="";
    volatile int epoch;
    long songDeadline;
    static final int BLUE=0xffbadcff, INK=0xff090b11;
    int dp(int v){return Math.round(getResources().getDisplayMetrics().density*v);}
    final class Orb extends View {
        final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);
        final Path wave=new Path();
        final float[] points=new float[340*3];
        Shader glow;
        protected void onSizeChanged(int w,int h,int oldw,int oldh){
            glow=new RadialGradient(w*.5f,h*.5f,Math.max(1,h*.65f),0x554258cc,0x00090b11,Shader.TileMode.CLAMP);
        }
        Orb(){super(Main.this);
            for(int i=0;i<340;i++){
                double y=1-2*(i+.5)/340,r=Math.sqrt(1-y*y);
                points[3*i]=(float)(r*Math.cos(2.39996323*i));points[3*i+1]=(float)y;points[3*i+2]=(float)(r*Math.sin(2.39996323*i));
            }
            setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);}
        @Override public void onWindowFocusChanged(boolean focused){
            super.onWindowFocusChanged(focused);if(focused)invalidate();
        }
        protected void onDraw(Canvas c){
            super.onDraw(c);
            double t=SystemClock.uptimeMillis()*.00065;
            float radius=Math.min(getHeight()*.36f,getWidth()*.23f);
            paint.setAlpha(255);paint.setStyle(Paint.Style.FILL);paint.setShader(glow);c.drawPaint(paint);paint.setShader(null);
            double ca=Math.cos(t),sa=Math.sin(t);
            c.translate(getWidth()/2f,getHeight()/2f);
            paint.setColor(0x886beaff);paint.setStrokeWidth(dp(1));paint.setStyle(Paint.Style.STROKE);
            for(int j=0;j<3;j++){
                c.save();c.rotate((float)(25*Math.sin(t+2*j)));
                c.drawOval(-radius*1.9f,-radius*.48f,radius*1.9f,radius*.48f,paint);c.restore();
            }
            paint.setStyle(Paint.Style.FILL);
            for(int i=0;i<340;i++){
                double y=points[3*i+1],x=points[3*i]*ca-points[3*i+2]*sa;
                double z=points[3*i]*sa+points[3*i+2]*ca;
                float size=(float)(radius*(1+.08*Math.sin(y*8+4*t))/(1-.18*z));
                paint.setColor(y<0?0xff6deedb:0xff99b5ff);paint.setAlpha((int)(140+110*z));
                c.drawCircle((float)(size*x),(float)(size*y),getHeight()*.006f,paint);
            }
            paint.setStyle(Paint.Style.STROKE);paint.setStrokeWidth(getResources().getDisplayMetrics().density*.7f);
            for(int j=0;j<12;j++){
                wave.reset();paint.setColor(j<6?0x506deedb:0x509b91fc);
                for(int k=0;k<=64;k++){
                    double a=k*Math.PI/32,f=1+.11*Math.sin(3*a+t+j*.23);
                    float px=(float)(Math.cos(a)*radius*f),py=(float)(radius*(Math.sin(a)*f*Math.cos(.15*j)+.19*Math.sin(2*a+j*.26+t)));
                    if(k==0)wave.moveTo(px,py);else wave.lineTo(px,py);
                }
                c.drawPath(wave,paint);
            }
            if(isShown()&&hasWindowFocus()&&android.animation.ValueAnimator.areAnimatorsEnabled())postInvalidateDelayed(50);
        }
    }
    void skin(View v,int rgb){
        GradientDrawable bg=new GradientDrawable();bg.setColor(rgb);bg.setCornerRadius(dp(22));bg.setStroke(dp(1),0x24ffffff);v.setBackground(bg);
        v.setPadding(dp(12),dp(9),dp(12),dp(9));
    }
    LinearLayout row(){
        LinearLayout l=new LinearLayout(this);l.setGravity(Gravity.CENTER_VERTICAL);
        root.addView(l,new LinearLayout.LayoutParams(-1,-2));return l;
    }
    TextView label(String s,int color,int size){
        TextView t=new TextView(this);t.setText(s);t.setTextSize(size);t.setTextColor(color);return t;
    }
    Button button(LinearLayout l,String s,View.OnClickListener action){
        Button b=new Button(this);b.setText(s);b.setAllCaps(false);b.setTextSize(13);b.setMinWidth(0);b.setMinimumWidth(0);b.setTextColor(BLUE);
        b.setOnClickListener(action);skin(b,0xff171b26);b.setPadding(dp(5),dp(6),dp(5),dp(6));LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,-2,1);
        p.setMargins(dp(2),dp(3),dp(2),dp(3));l.addView(b,p);return b;
    }
    void note(String s,boolean mine){
        TextView t=label((mine?"आप\n":"JARVIS\n")+s,mine?0xfffafcff:BLUE,16);t.setTextIsSelectable(true);
        skin(t,mine?0xff202639:0xff121620);hero.setVisibility(View.GONE);suggestions.setVisibility(View.GONE);
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);
        p.setMargins(dp(mine?28:0),dp(5),dp(mine?0:28),dp(5));chat.addView(t,p);
        if(chat.getChildCount()>80)chat.removeViewAt(0);
        scroll.post(()->scroll.fullScroll(View.FOCUS_DOWN));
    }
    public void onCreate(Bundle b){
        super.onCreate(b);
        root=new LinearLayout(this);root.setOrientation(LinearLayout.VERTICAL);root.setBackgroundColor(INK);
        root.setFocusableInTouchMode(true);root.requestFocus();
        root.setPadding(dp(12),dp(8),dp(12),dp(10));
        if(Build.VERSION.SDK_INT>=35)root.setOnApplyWindowInsetsListener((v,i)->{
            Insets a=i.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.ime()|WindowInsets.Type.displayCutout());
            v.setPadding(a.left+dp(12),a.top+dp(8),a.right+dp(12),a.bottom+dp(8));return i;});
        setContentView(root);
        getWindow().setStatusBarColor(INK);getWindow().setNavigationBarColor(INK);
        LinearLayout head=row();
        Button menu=button(head,"⋮",v->menu());menu.setContentDescription("Menu · Earning and Trading");
        menu.setLayoutParams(new LinearLayout.LayoutParams(dp(42),dp(42)));
        TextView title=label("  ✳  Jarvis One",0xffedf4ff,19);title.setTypeface(Typeface.DEFAULT_BOLD);
        head.addView(title,new LinearLayout.LayoutParams(0,-2,1));
        status=label("मेरा AI  ↗",0xff91decc,12);status.setMaxLines(2);
        status.setOnClickListener(v->{if(token.isEmpty())connectDirect(false);else ask("status");});
        status.setGravity(Gravity.END|Gravity.CENTER_VERTICAL);head.addView(status,new LinearLayout.LayoutParams(0,dp(48),.87f));
        LinearLayout bar=row();bar.setPadding(0,dp(10),0,dp(8));
        interrupt=button(bar,"■ Stop",v->halt(""));interrupt.setVisibility(View.GONE);
        Button live=button(bar,"▣  Live screen",v->liveScreen());
        live.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1.5f));skin(live,0xffeaf5ff);live.setTextColor(INK);live.setPadding(0,0,0,0);
        button(bar,"PC control",v->pcActions());voiceButton=button(bar,"Voice",v->longMic.choose());button(bar,"Models",v->models());
        FrameLayout body=new FrameLayout(this);root.addView(body,new LinearLayout.LayoutParams(-1,0,1));
        scroll=new ScrollView(this);chat=new LinearLayout(this);chat.setOrientation(LinearLayout.VERTICAL);scroll.addView(chat);
        body.addView(scroll,new FrameLayout.LayoutParams(-1,-1));
        hero=new LinearLayout(this);hero.setOrientation(LinearLayout.VERTICAL);hero.setGravity(Gravity.CENTER);
        body.addView(hero,new FrameLayout.LayoutParams(-1,-1));
        Orb orb=new Orb();hero.addView(orb,new LinearLayout.LayoutParams(-1,dp(205)));
        TextView greeting=label("आज क्या करें?",0xfff2f4ff,32);greeting.setTypeface(Typeface.DEFAULT_BOLD);hero.addView(greeting);
        TextView hint=label("बोलिए, लिखिए या PC की स्क्रीन देखिए।",0xffabb4c7,15);hero.addView(hint);
        body.addOnLayoutChangeListener((v,l,t,r,bt,ol,ot,or,ob)->{
            int h=bt-t;
            orb.setVisibility(h<dp(140)?View.GONE:View.VISIBLE);
            int height=Math.min(dp(205),Math.max(dp(74),h-dp(90)));
            if(orb.getLayoutParams().height!=height){ViewGroup.LayoutParams p=orb.getLayoutParams();p.height=height;orb.setLayoutParams(p);}
            hint.setVisibility(h<dp(115)?View.GONE:View.VISIBLE);
        });
        optionsBar=row();optionsBar.setVisibility(View.GONE);
        language=new Spinner(this);language.setAdapter(new ArrayAdapter<String>(this,android.R.layout.simple_spinner_dropdown_item,new String[]{"हिन्दी","English"}));optionsBar.addView(language);
        voices=new Spinner(this);optionsBar.addView(voices,new LinearLayout.LayoutParams(0,-2,1));read=new CheckBox(this);read.setText("बोलें");optionsBar.addView(read);
        read.setOnCheckedChangeListener((v,on)->{if(on)startSpeech();else if(speech!=null)speech.stop();});
        micStatus=label("",0xff97ead7,13);micStatus.setMaxLines(2);root.addView(micStatus);micStatus.setVisibility(View.GONE);
        longMic=new LongMic(this);
        LinearLayout composer=new LinearLayout(this);composer.setOrientation(LinearLayout.VERTICAL);skin(composer,0xff191e2b);
        root.addView(composer,new LinearLayout.LayoutParams(-1,-2));
        input=new EditText(this);input.setHint("Jarvis से कुछ भी पूछें…");input.setTextSize(17);input.setMaxLines(3);
        input.setBackgroundColor(Color.TRANSPARENT);input.setHintTextColor(0xff99a5bb);input.setPadding(dp(4),dp(6),dp(4),dp(10));
        composer.addView(input,new LinearLayout.LayoutParams(-1,-2));
        LinearLayout actions=new LinearLayout(this);composer.addView(actions,new LinearLayout.LayoutParams(-1,-2));
        Button plus=button(actions,"＋",v->attachments());plus.setContentDescription("फ़ाइल जोड़ें");
        engine=button(actions,"Auto ⌄",v->models());engine.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1.85f));
        Button clear=button(actions,"Clear",v->clearConversation());
        micButton=button(actions,"माइक",v->{if(longMic.running)longMic.stop();else longMic.startCommands();});
        send=button(actions,"↑",v->submit());skin(send,0xffedf5ff);send.setTextColor(INK);send.setTextSize(21);send.setPadding(0,0,0,0);send.setContentDescription("Send");
        suggestions=row();suggestions.setPadding(0,dp(8),0,dp(4));
        button(suggestions,"YouTube खोलो",v->ask("YouTube खोलो"));button(suggestions,"प्लान बनाओ",v->ask("आज का प्लान बनाओ"));button(suggestions,"ऐप खोजें",v->apps(""));
        input.setOnFocusChangeListener((v,focus)->suggestions.setVisibility(!focus&&chat.getChildCount()==0?View.VISIBLE:View.GONE));
    }
    LinearLayout hero,suggestions,optionsBar;
    Button engine;
    String model="";
    void startSpeech(){
        if(speech!=null)return;
        speech=new TextToSpeech(this,code->{if(code==TextToSpeech.SUCCESS)runOnUiThread(()->{
            if(speech==null)return;
            Set<Voice> available=speech.getVoices();if(available==null)return;
            ArrayList<String> names=new ArrayList<>();names.add("Default");
            for(Voice voice:available){
                String lang=voice.getLocale().getLanguage();
                if(!voice.isNetworkConnectionRequired()&&(lang.equals("en")||lang.equals("hi"))){options.add(voice);names.add(voice.getName());}
            }
            voices.setAdapter(new ArrayAdapter<String>(this,android.R.layout.simple_spinner_dropdown_item,names));
        });});
    }
    void offlineStudio(){offlineStudio("studio");}
    void offlineStudio(String entry){
        if(longMic.running)longMic.stop();
        try(InputStream in=getAssets().open("studio.html")){
            String html=new String(bounded(in,1200000),"UTF-8");
            if(entry.equals("earn")||entry.equals("trade"))html=html.replace("window.jarvisEntry='studio'","window.jarvisEntry='"+entry+"'");
            android.webkit.WebView web=new android.webkit.WebView(this);
            android.webkit.WebSettings opts=web.getSettings();
            opts.setAllowFileAccess(false);opts.setAllowContentAccess(false);
            opts.setBlockNetworkLoads(true);opts.setDomStorageEnabled(true);
            opts.setJavaScriptEnabled(true);
            web.setWebViewClient(new android.webkit.WebViewClient(){
                public boolean shouldOverrideUrlLoading(android.webkit.WebView v,android.webkit.WebResourceRequest r){return true;}
            });
            web.setWebChromeClient(new android.webkit.WebChromeClient());
            Dialog panel=new Dialog(this,android.R.style.Theme_Material_NoActionBar);
            LinearLayout wrap=new LinearLayout(this);
            wrap.setOrientation(LinearLayout.VERTICAL);
            Button close=new Button(this);close.setText("← Jarvis One");close.setOnClickListener(v->panel.dismiss());
            wrap.addView(close,new LinearLayout.LayoutParams(-1,-2));
            wrap.addView(web,new LinearLayout.LayoutParams(-1,0,1));
            panel.setContentView(wrap);
            panel.setOnDismissListener(d->{wrap.removeView(web);web.destroy();});
            panel.show();
            web.loadDataWithBaseURL("https://studio.jarvis.invalid/",html,"text/html","UTF-8",null);
        }catch(Exception e){note("Studio खोलने के लिए Android WebView जाँचें।",false);}
    }
    void menu(){
        String[] labels={"मेरा AI · बिना PC","दिनभर के काम","Earning","Trading · Paper only","PC जोड़ें","PC की स्थिति","फ़ोन के ऐप","GitHub प्रोजेक्ट","Excel कॉपी","भाषा और आवाज़","बोलना रोकें","चैट साफ़ करें","Disconnect","Studio · Offline"};
        new AlertDialog.Builder(this).setTitle("Jarvis One  ·  3.3 Beta").setItems(labels,(d,i)->{
            if(i<2){connectDirect(i==1);return;}
            i-=2;
            if(i<2){offlineStudio(i==0?"earn":"trade");return;}
            i-=2;
            switch(i){
                case 0:pairDialog();break;
                case 1:if(token.isEmpty())pairDialog();else ask("status");break;
                case 2:apps("");break;
                case 3:github(input.getText().toString().trim());break;
                case 4:chooseSheet();break;
                case 5:startSpeech();optionsBar.setVisibility(optionsBar.getVisibility()==View.GONE?View.VISIBLE:View.GONE);break;
                case 6:if(speech!=null)speech.stop();break;
                case 7:clearConversation();break;
                case 8:disconnect();break;
                case 9:offlineStudio();break;
            }
        }).show();
    }
    void submit(){
        if(longMic.running)longMic.stop();
        String text=input.getText().toString().trim();
        if(text.isEmpty())return;
        if(text.length()>2400){Toast.makeText(this,"2400 अक्षर तक लिखें।",Toast.LENGTH_SHORT).show();return;}
        input.setText("");ask(text);
    }
    void clearConversation(){
        if(longMic.running)longMic.stop();
        if(!send.isEnabled())return;
        root.requestFocus();input.setText("");songDeadline=0;chat.removeAllViews();hero.setVisibility(View.VISIBLE);
        suggestions.setVisibility(View.VISIBLE);input.setHint("Jarvis से कुछ भी पूछें…");
        if(speech!=null)speech.stop();
        turns.clear();if(!token.isEmpty())request(false,"clear");
    }
    void disconnect(){
        final String target=url,fp=pin,auth=token;
        reset();
        if(!auth.isEmpty())tasks.submit(()->{
            HttpsURLConnection c=null;
            try{c=openPinned(target,fp,auth,"/disconnect");c.setReadTimeout(6000);c.getOutputStream().close();c.getResponseCode();}
            catch(Exception ignored){}finally{if(c!=null)c.disconnect();}
        });
    }
    void pcActions(){
        if(token.isEmpty()){pairDialog();return;}
        String[] names={"Live screen","PC की स्थिति","File Explorer","Windows Settings","Paint","Calculator","अपनी कमांड"};
        String[] commands={"","status","open file explorer","open settings","open paint","open calculator",""};
        new AlertDialog.Builder(this).setTitle("PC control · PC पर अनुमति दें").setItems(names,(d,i)->{
            if(i==0)liveScreen();
            else if(i==6){input.setHint("PC के लिए कमांड लिखें");input.requestFocus();}
            else request(false,commands[i]);
        }).show();
    }
    void attachments(){
        new AlertDialog.Builder(this).setTitle("फ़ाइल जोड़ें").setItems(new String[]{"फ़ोटो या वीडियो","PDF या दस्तावेज़","Excel कॉपी","GitHub लिंक"},(d,i)->{
            if(i==2){chooseSheet();return;}
            if(i==3){github(input.getText().toString().trim());return;}
            if(token.isEmpty()){pairDialog();return;}
            Intent pick=new Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*").addCategory(Intent.CATEGORY_OPENABLE);
            pick.putExtra(Intent.EXTRA_MIME_TYPES,i==0?new String[]{"image/*","video/*"}:new String[]{"application/pdf","text/plain","text/csv",XLSX,"application/vnd.openxmlformats-officedocument.wordprocessingml.document","application/vnd.openxmlformats-officedocument.presentationml.presentation"});
            try{startActivityForResult(pick,10);}catch(ActivityNotFoundException e){note("फ़ाइल पिकर उपलब्ध नहीं है।",false);}
        }).show();
    }
    void preloadModels(){
        int id=epoch;
        String target=url,fp=pin,auth=token;
        previews.submit(()->{
            HttpsURLConnection conn=null;
            try{
                conn=openPinned(target,fp,auth,"/models");conn.getOutputStream().close();
                org.json.JSONArray a;
                try(InputStream in=conn.getInputStream()){a=new JSONObject(new String(bounded(in,200000),"UTF-8")).getJSONArray("models");}
                for(int i=0;i<a.length();i++){
                    String m=a.getString(i);
                    if(m.startsWith("claude-3-freecc-no-thinking/")&&m.endsWith("/qwen4-35b-a3b")){
                        runOnUiThread(()->{if(epoch==id)expert=m;});break;
                    }
                }
            }catch(Exception ignored){}finally{if(conn!=null)conn.disconnect();}
        });
    }
    void models(){
        if(token.isEmpty()){connectDirect(false);return;}
        int generation=epoch;
        final String target=url,fp=pin,auth=token;
        engine.setEnabled(false);
        tasks.submit(()->{
            HttpsURLConnection c=null;
            try{
                c=openPinned(target,fp,auth,"/models");c.getOutputStream().close();
                org.json.JSONArray ids;
                try(InputStream in=c.getInputStream()){ids=new JSONObject(new String(bounded(in,200000),"UTF-8")).getJSONArray("models");}
                String[] labels=new String[ids.length()+1];labels[0]="Auto · Quick / Analysis";
                for(int i=0;i<ids.length();i++)labels[i+1]=ids.getString(i);
                runOnUiThread(()->{
                    if(epoch!=generation||isFinishing())return;
                    new AlertDialog.Builder(this).setTitle("Models · "+ids.length()).setItems(labels,(d,i)->{
                        model=i==0?"":labels[i];engine.setText(i==0?"Auto ⌄":"Manual ⌄");
                    }).show();
                });
            }catch(Exception e){runOnUiThread(()->{if(epoch==generation)note("मॉडल सूची के लिए PC और FCC जाँचें।",false);});}
            finally{if(c!=null)c.disconnect();runOnUiThread(()->engine.setEnabled(true));}
        });
    }
    final class MarkedPreview extends ImageView {
        float px=-1,py; Paint pen=new Paint(Paint.ANTI_ALIAS_FLAG);
        Runnable hide=()->{px=-1;invalidate();};
        MarkedPreview(){super(Main.this);pen.setColor(0xff4aefdc);pen.setStyle(Paint.Style.STROKE);pen.setStrokeWidth(dp(3));}
        public boolean onTouchEvent(MotionEvent e){
            if(e.getAction()==MotionEvent.ACTION_DOWN&&getDrawable()!=null){
                px=e.getX();py=e.getY();removeCallbacks(hide);postDelayed(hide,3500);invalidate();
            }
            return true;
        }
        protected void onDraw(Canvas canvas){super.onDraw(canvas);if(px>=0&&getDrawable()!=null)canvas.drawCircle(px,py,dp(18),pen);}
    }
    int previewId;
    AlertDialog previewDialog;
    void liveScreen(){
        if(token.isEmpty()){pairDialog();return;}
        int id=++previewId;
        LinearLayout panel=new LinearLayout(this);panel.setOrientation(LinearLayout.VERTICAL);
        TextView info=label("PC पर Devices खोलें और फ़ोन पर विंडो दिखाएँ चुनें।",BLUE,14);
        info.setPadding(dp(16),dp(8),dp(16),dp(8));panel.addView(info);
        MarkedPreview preview=new MarkedPreview();preview.setScaleType(ImageView.ScaleType.FIT_CENTER);
        panel.addView(preview,new LinearLayout.LayoutParams(-1,Math.min(dp(370),getResources().getDisplayMetrics().heightPixels/2)));
        previewDialog=new AlertDialog.Builder(this).setTitle("Live screen · PC").setView(panel).setNegativeButton("बंद करें",null).create();
        previewDialog.setOnDismissListener(d->{previewId++;preview.setImageDrawable(null);});
        previewDialog.show();pollScreen(id,preview,info);
    }
    protected void onPause(){
        if(longMic!=null&&longMic.running)longMic.stop();
        if(previewDialog!=null)previewDialog.dismiss();
        super.onPause();
    }
    void pollScreen(int id,ImageView image,TextView info){
        if(id!=previewId||token.isEmpty()||isFinishing()||isDestroyed())return;
        final String target=url,fp=pin,auth=token;
        previews.submit(()->{
            HttpsURLConnection c=null;Bitmap bitmap=null;String message="PC पर Devices में विंडो चुनकर शेयर करें।";
            try{
                c=openPinned(target,fp,auth,"/preview");c.setReadTimeout(4500);c.getOutputStream().close();
                int code=c.getResponseCode();
                if(code==200){
                    byte[] data;
                    try(InputStream in=c.getInputStream()){data=bounded(in,2500000);}
                    bitmap=BitmapFactory.decodeByteArray(data,0,data.length);
                    if(bitmap!=null)message="Live · निशान लगाने के लिए छुएँ";
                }else if(code==403)message="कनेक्शन समाप्त। PC दोबारा जोड़ें।";
            }catch(Exception e){message="PC कनेक्शन जाँचें।";}
            finally{if(c!=null)c.disconnect();}
            final Bitmap frame=bitmap;final String label=message;
            runOnUiThread(()->{
                if(previewId!=id||isFinishing()||isDestroyed())return;
                image.setImageBitmap(frame);info.setText(label);
                if(!label.startsWith("कनेक्शन समाप्त"))image.postDelayed(()->pollScreen(id,image,info),frame==null?1500:240);
            });
        });
    }
    void attach(android.net.Uri uri){
        String type=getContentResolver().getType(uri);
        if(type==null||token.isEmpty())return;
        String prompt=input.getText().toString().trim();
        final String selected=model;
        final String question=prompt.isEmpty()?"इस फ़ाइल की मुख्य बातें बताओ।":prompt;
        if(question.length()>600){note("सवाल 600 अक्षर तक रखें।",false);return;}
        final String target=url,fp=pin,auth=token;
        final int generation=epoch;
        new AlertDialog.Builder(this).setTitle("फ़ाइल का विश्लेषण").setMessage("फ़ोटो, वीडियो के चार फ़्रेम या दस्तावेज़ (3 MB तक) PC पर भेजें? FCC क्लाउड का इस्तेमाल कर सकता है।\n\n"+question)
        .setNegativeButton("रद्द",null).setPositiveButton("भेजें",(d,w)->{
            if(epoch!=generation)return;
            if(longMic.running)longMic.stop();
            send.setEnabled(false);note(question,true);input.setText("");
            tasks.submit(()->{
                HttpsURLConnection c=null;
                try{
                    byte[] raw;
                    String kind="txt";
                    if(type.startsWith("video/")||type.startsWith("image/")){
                        Bitmap img;
                        if(type.startsWith("video/")){
                            android.media.MediaMetadataRetriever reader=new android.media.MediaMetadataRetriever();
                            try{
                                reader.setDataSource(this,uri);
                                long duration=Long.parseLong(reader.extractMetadata(android.media.MediaMetadataRetriever.METADATA_KEY_DURATION));
                                img=Bitmap.createBitmap(1024,1024,Bitmap.Config.ARGB_8888);
                                Canvas grid=new Canvas(img);grid.drawColor(Color.BLACK);
                                for(int k=0;k<4;k++){
                                    long stamp=duration*1000*(2*k+1)/8;
                                    Bitmap part;
                                    if(Build.VERSION.SDK_INT>=27){
                                        part=reader.getScaledFrameAtTime(stamp,android.media.MediaMetadataRetriever.OPTION_CLOSEST,512,512);
                                    }else{
                                        Bitmap original=reader.getFrameAtTime(stamp,android.media.MediaMetadataRetriever.OPTION_CLOSEST);
                                        if(original==null)throw new IOException();
                                        double scale=512.0/Math.max(original.getWidth(),original.getHeight());
                                        part=Bitmap.createScaledBitmap(original,Math.max(1,(int)(original.getWidth()*scale)),Math.max(1,(int)(original.getHeight()*scale)),true);
                                        if(part!=original)original.recycle();
                                    }
                                    if(part==null)throw new IOException();
                                    grid.drawBitmap(part,512*(k%2)+(512-part.getWidth())/2,512*(k/2)+(512-part.getHeight())/2,null);
                                    part.recycle();
                                }
                                kind="video";
                            }finally{reader.release();}
                        }else{
                            BitmapFactory.Options o=new BitmapFactory.Options();o.inJustDecodeBounds=true;
                            try(InputStream in=getContentResolver().openInputStream(uri)){BitmapFactory.decodeStream(in,null,o);}
                            o.inJustDecodeBounds=false;o.inSampleSize=1;
                            while(Math.max(o.outWidth,o.outHeight)/o.inSampleSize>1600)o.inSampleSize*=2;
                            try(InputStream in=getContentResolver().openInputStream(uri)){img=BitmapFactory.decodeStream(in,null,o);}
                            kind="image";
                        }
                        if(img==null)throw new IOException();
                        ByteArrayOutputStream bytes=new ByteArrayOutputStream();img.compress(Bitmap.CompressFormat.JPEG,85,bytes);img.recycle();raw=bytes.toByteArray();
                    }else{
                        if(type.equals(XLSX))kind="xlsx";
                        else if(type.equals("application/pdf"))kind="pdf";
                        else if(type.contains("wordprocessingml"))kind="docx";
                        else if(type.contains("presentationml"))kind="pptx";
                        try(InputStream in=getContentResolver().openInputStream(uri)){raw=bounded(in,3000000);}
                    }
                    if(raw.length>3000000||epoch!=generation)throw new IOException();
                    c=openPinned(target,fp,auth,"/attachment");c.setRequestProperty("Content-Type","application/octet-stream");
                    if(!selected.isEmpty())c.setRequestProperty("X-Model",selected);
                    c.setRequestProperty("X-Kind",kind);
                    c.setRequestProperty("X-Question",android.util.Base64.encodeToString(question.getBytes("UTF-8"),android.util.Base64.NO_WRAP));
                    try(OutputStream out=c.getOutputStream()){out.write(raw);}
                    String result;
                    try(InputStream in=c.getInputStream()){result=new JSONObject(new String(bounded(in,200000),"UTF-8")).getString("answer");}
                    runOnUiThread(()->{if(epoch==generation)answer(result);});
                }catch(Exception e){runOnUiThread(()->{if(epoch==generation)note("फ़ाइल नहीं पढ़ी जा सकी। फ़ॉर्मेट, आकार और FCC जाँचें।",false);});}
                finally{if(c!=null)c.disconnect();runOnUiThread(()->{if(epoch==generation)send.setEnabled(true);});}
            });
        }).show();
    }

    void reset(){
        directBase=directKey=directModel="";turns.clear();
        if(longMic!=null)longMic.stop();
        turnId++;expert="";draft="";interrupt.setVisibility(View.GONE);epoch++;songDeadline=0;pending=null;token="";url="";pin="";send.setEnabled(true);
        model="";engine.setText("Auto ⌄");hero.setVisibility(View.VISIBLE);suggestions.setVisibility(View.VISIBLE);status.setText("मेरा AI  ↗");if(speech!=null)speech.stop();chat.removeAllViews();
    }
    void listen(){
        if(speech!=null)speech.stop();
        Intent i=new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
        i.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL,RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
        i.putExtra(RecognizerIntent.EXTRA_LANGUAGE,language.getSelectedItemPosition()==0?"hi-IN":"en-IN");
        i.putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE,true);
        try{startActivityForResult(i,7);}catch(ActivityNotFoundException e){note("Speech recognition unavailable",false);}
    }
    protected void onActivityResult(int id,int code,Intent i){
        super.onActivityResult(id,code,i);
        if(id==10){if(code==RESULT_OK&&i!=null&&i.getData()!=null&&"content".equals(i.getData().getScheme()))attach(i.getData());return;}
        if(id==8||id==9){
            byte[] result=pending;pending=null;
            if(code!=RESULT_OK||i==null||i.getData()==null||token.isEmpty())return;
            android.net.Uri uri=i.getData();
            if(!"content".equals(uri.getScheme()))return;
            if(id==8)sheetDialog(uri);
            else if(result!=null && !uri.equals(source))tasks.submit(()->{
                try{
                    try(OutputStream out=getContentResolver().openOutputStream(uri,"w")){out.write(result);}
                    runOnUiThread(()->note("Excel कॉपी सेव हुई।",false));
                }catch(Exception e){runOnUiThread(()->note("कॉपी सेव नहीं हुई।",false));}
            });
            else note("कॉपी के लिए अलग फ़ाइल चुनें।",false);
            return;
        }
        if(id==7&&code==RESULT_OK&&i!=null){
            ArrayList<String> list=i.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS);
            if(list!=null&&!list.isEmpty()){
                String heard=list.get(0);
                if(songDeadline>SystemClock.elapsedRealtime()||heard.matches("(?i).*(youtube|यू ?ट्यूब|यूटुब).*")){
                    input.setText("");if(!music(heard,true))input.setText(heard);
                }else input.setText(heard);
            }
        }
    }
    void pairDialog(){
        if(!send.isEnabled())return;
        EditText t=new EditText(this);t.setHint("OMEGA1|…");t.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD);
        new AlertDialog.Builder(this).setTitle("Pair with PC").setView(t).setNegativeButton("Cancel",null)
        .setPositiveButton("Pair",(d,w)->pair(t.getText().toString().trim())).show();
    }
    void pair(String code){
        String[] p=code.split("\\|");
        try{
            if(p.length!=5||!p[0].equals("OMEGA1")||!p[1].matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}")||
               !InetAddress.getByName(p[1]).isSiteLocalAddress()||!p[2].matches("\\d{1,5}")||
               !p[3].matches("[a-f0-9]{64}")||!p[4].matches("[A-Za-z0-9_-]{32}"))throw new IOException();
        }catch(Exception e){note("कोड जाँचें।",false);return;}
        reset();url="https://"+p[1]+":"+p[2];pin=p[3];request(true,p[4]);
    }
    void visit(String url){
        try{startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse(url)));}
        catch(Exception e){note("ब्राउज़र नहीं मिला।",false);}
    }
    void apps(String initial){
        final android.content.pm.PackageManager pm=getPackageManager();
        Intent launcher=new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
        final TreeMap<String,ComponentName> names=new TreeMap<>(String.CASE_INSENSITIVE_ORDER);
        for(android.content.pm.ResolveInfo item:pm.queryIntentActivities(launcher,0)){
            android.content.pm.ActivityInfo a=item.activityInfo;
            if(a.exported && !getPackageName().equals(a.packageName)){
                names.put(item.loadLabel(pm)+" · "+a.packageName,new ComponentName(a.packageName,a.name));
            }
        }
        if(!initial.isEmpty()){
            ComponentName match=null;
            for(Map.Entry<String,ComponentName> e:names.entrySet()){
                if(e.getKey().split(" · ")[0].equalsIgnoreCase(initial.trim())){
                    if(match!=null){match=null;break;}match=e.getValue();
                }
            }
            if(match!=null)try{
                startActivity(Intent.makeMainActivity(match));return;
            }catch(RuntimeException ignored){}
        }
        EditText search=new EditText(this);search.setHint("ऐप का नाम");search.setSingleLine();
        ListView list=new ListView(this);
        ArrayAdapter<String> adapter=new ArrayAdapter<>(this,android.R.layout.simple_list_item_1);
        list.setAdapter(adapter);
        LinearLayout body=new LinearLayout(this);body.setOrientation(LinearLayout.VERTICAL);
        body.addView(search);body.addView(list,new LinearLayout.LayoutParams(-1,dp(260)));
        AlertDialog dialog=new AlertDialog.Builder(this).setTitle("फ़ोन के ऐप").setView(body)
            .setNegativeButton("बंद",null).setPositiveButton("Play Store",(d,w)->visit("https://play.google.com/store/search?c=apps&q="+android.net.Uri.encode(search.getText().toString()))).create();
        search.addTextChangedListener(new android.text.TextWatcher(){
            public void beforeTextChanged(CharSequence s,int start,int count,int after){}
            public void afterTextChanged(android.text.Editable s){}
            public void onTextChanged(CharSequence s,int start,int before,int count){
                adapter.clear();
                for(String name:names.keySet())if(name.toLowerCase(Locale.ROOT).contains(s.toString().toLowerCase(Locale.ROOT)))adapter.add(name);
            }
        });
        search.setText(initial);
        list.setOnItemClickListener((p,v,pos,id)->{
            ComponentName target=names.get(adapter.getItem(pos));
            try{startActivity(Intent.makeMainActivity(target));dialog.dismiss();}
            catch(Exception e){note("ऐप खोलना संभव नहीं हुआ।",false);}
        });
        dialog.show();
    }
    void github(String text){
        java.util.regex.Matcher m=java.util.regex.Pattern.compile("(?i)^https://github[.]com/([a-z0-9-]+/[a-z0-9_.-]+)(?:/.*)?$").matcher(text);
        if(!m.matches()){note("GitHub रिपॉज़िटरी लिंक लिखें और GitHub दबाएँ।",false);return;}
        String repo=m.group(1).replaceFirst("[.]git$","");
        int generation=epoch;
        tasks.submit(()->{
            HttpsURLConnection c=null;
            try{
                c=(HttpsURLConnection)new URL("https://api.github.com/repos/"+repo).openConnection();
                c.setConnectTimeout(10000);c.setReadTimeout(12000);c.setInstanceFollowRedirects(false);
                c.setRequestProperty("User-Agent","Jarvis-One-Android");
                StringBuilder buf=new StringBuilder();
                try(BufferedReader reader=new BufferedReader(new InputStreamReader(c.getInputStream(),"UTF-8"))){
                    char[] chars=new char[4096];int n;
                    while((n=reader.read(chars))!=-1){if(buf.length()+n>200000)throw new IOException();buf.append(chars,0,n);}
                }
                JSONObject obj=new JSONObject(buf.toString());
                String info=repo+" · "+obj.optString("language")+"\n"+obj.optString("description");
                runOnUiThread(()->{
                    if(epoch!=generation||isFinishing()||isDestroyed())return;
                    note(info,false);
                    new AlertDialog.Builder(this).setTitle(repo).setMessage(info)
                        .setPositiveButton("GitHub खोलें",(d,w)->visit("https://github.com/"+repo))
                        .setNeutralButton("PC से पूछें",(d,w)->ask("इस सार्वजनिक प्रोजेक्ट के विवरण को समझाएँ। "+info))
                        .setNegativeButton("बंद",null).show();
                });
            }catch(Exception e){runOnUiThread(()->{if(epoch==generation)note("GitHub डेटा नहीं मिला। लिंक और नेटवर्क जाँचें।",false);});}
            finally{if(c!=null)c.disconnect();}
        });
    }
    boolean music(String text,boolean spoken){
        String clean=text.replaceFirst("(?i)^(?:jarvis|जार्विस|जारविस)[, ]*","").trim();
        boolean following=songDeadline>SystemClock.elapsedRealtime();
        if(!following&&!clean.matches("(?i).*(youtube|यू ?ट्यूब|यूटुब).*"))return false;
        if(clean.matches("(?i).*(कैसे|क्यों|क्या है|how to|what is).*")){songDeadline=0;return false;}
        songDeadline=0;
        if(clean.matches("(?i)cancel|stop|रहने दो|बंद करो|बस")){note("ठीक है।",false);return true;}
        String query=clean.replaceAll("(?i)youtube|यू ?ट्यूब|यूटुब"," ").trim();
        for(int i=0;i<4;i++)query=query.replaceFirst("(?i)^(?:open|खोलो|खोलकर|खोल दो|kholo|पर|पे|में|play|search|चलाओ|गाना चलाओ)(?: +|$)","")
            .replaceFirst("(?i)(?:^| +)(गाना|सॉन्ग|song|चलाओ|चला दो|बजाओ|सर्च करो|खोलो|kholo|play karo)$","").trim();
        if(query.isEmpty()){
            songDeadline=SystemClock.elapsedRealtime()+150000;
            note("YouTube पर क्या सुनना या देखना है?",false);
            input.setHint("गाने का नाम लिखें या बोलें");
            if(spoken)listen();
            return true;
        }
        input.setHint("सवाल या कमांड लिखें");
        note("YouTube · "+query,true);
        Intent play=new Intent(android.provider.MediaStore.INTENT_ACTION_MEDIA_PLAY_FROM_SEARCH);
        play.setPackage("com.google.android.youtube");play.putExtra(SearchManager.QUERY,query);
        try{startActivity(play);}
        catch(ActivityNotFoundException|SecurityException e){visit("https://www.youtube.com/results?search_query="+android.net.Uri.encode(query));}
        return true;
    }
    String directBase="",directKey="",directModel="";
    ArrayList<JSONObject> turns=new ArrayList<>();
    String httpsBase(String s)throws Exception{
        URI u=new URI(s.trim());
        if(!"https".equalsIgnoreCase(u.getScheme())||u.getHost()==null||u.getRawUserInfo()!=null||
           u.getRawQuery()!=null||u.getRawFragment()!=null||u.getHost().equalsIgnoreCase("localhost")||
           u.getHost().startsWith("127.")||u.getHost().equals("[::1]"))throw new IOException();
        return u.toASCIIString().replaceAll("/+$","");
    }
    EditText field(LinearLayout form,String hint,String content,boolean secret){
        EditText t=new EditText(this);t.setHint(hint);t.setSingleLine(true);
        t.setInputType(InputType.TYPE_CLASS_TEXT|(secret?InputType.TYPE_TEXT_VARIATION_PASSWORD:InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS));
        t.setSaveEnabled(false);t.setText(content);form.addView(t);return t;
    }
    void connectDirect(boolean jobs){
        if(!send.isEnabled())return;
        SharedPreferences prefs=getSharedPreferences("servers",MODE_PRIVATE);
        LinearLayout form=new LinearLayout(this);form.setOrientation(LinearLayout.VERTICAL);form.setPadding(dp(20),dp(8),dp(20),0);
        ScrollView wrap=new ScrollView(this);wrap.addView(form);
        TextView hint=new TextView(this);
        hint.setText(jobs?"Cloudflare Worker या Jarvis सर्वर का HTTPS पता दें। फ़ोन बंद होने पर भी सर्वर तय समय पर काम करेगा।":"OpenAI-compatible HTTPS पता और मॉडल ID डालें। सवाल सीधे इसी सर्वर को भेजे जाएँगे। कुंजी सिर्फ़ इस सत्र तक रहेगी।");
        form.addView(hint);
        EditText base=field(form,jobs?"https://jobs.example.com":"https://server.example.com/v1",prefs.getString(jobs?"jobs":"api",""),false);
        EditText id=jobs?null:field(form,"Model ID",prefs.getString("model",""),false);
        EditText key=jobs?null:field(form,"API key (optional)","",true);
        if(!jobs){
            String[][] providers={{"OpenRouter","https://openrouter.ai/api/v1","openrouter/free"},
                {"Groq","https://api.groq.com/openai/v1","openai/gpt-oss-20b"},
                {"Gemini","https://generativelanguage.googleapis.com/v1beta/openai","gemini-3.1-flash-lite"},
                {"Cloudflare AI","https://api.cloudflare.com/client/v4/accounts/ACCOUNT_ID/ai/v1","@cf/meta/llama-3.1-8b-instruct-fast"}};
            Button presets=new Button(this);presets.setText("AI सर्वर चुनें  ▾");presets.setAllCaps(false);
            form.addView(presets,2);
            presets.setOnClickListener(unused->new AlertDialog.Builder(this).setTitle("अपना खाता चुनें · मुफ़्त उपयोग सीमित है")
                .setItems(new String[]{"OpenRouter","Groq","Gemini","Cloudflare AI","अपना HTTPS सर्वर"},(picker,position)->{
                    String[] selected=position<providers.length?providers[position]:new String[]{"Custom","",""};
                    key.setText("");base.setText(selected[1]);id.setText(selected[2]);presets.setText(selected[0]+" ▾");
                    if(position==3){base.requestFocus();base.setSelection(selected[1].indexOf("ACCOUNT_ID"),selected[1].indexOf("ACCOUNT_ID")+10);}
                }).show());
            base.addTextChangedListener(new android.text.TextWatcher(){
                public void beforeTextChanged(CharSequence s,int start,int count,int after){}
                public void onTextChanged(CharSequence s,int start,int before,int count){if(key.length()>0)key.setText("");}
                public void afterTextChanged(android.text.Editable s){}
            });
        }
        AlertDialog dialog=new AlertDialog.Builder(this).setTitle(jobs?"दिनभर के काम":"मेरा AI · बिना PC").setView(wrap)
            .setNegativeButton("बंद करें",null).setPositiveButton(jobs?"खोलें":"जोड़ें",null).create();
        dialog.show();
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v->{
            try{
                String target=httpsBase(base.getText().toString());
                if(target.contains("ACCOUNT_ID")){base.setError("Cloudflare Account ID डालें");return;}
                if(jobs){
                    startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse(target)));
                    prefs.edit().putString("jobs",target).apply();
                }else{
                    String name=id.getText().toString().trim();
                    if(name.isEmpty()){id.setError("Model ID डालें");return;}
                    String k=key.getText().toString().trim();
                    if(k.contains("\r")||k.contains("\n")){key.setError("API key जाँचें");return;}
                    if(!token.isEmpty())disconnect();
                    reset();directBase=target;directModel=name;directKey=k;
                    prefs.edit().putString("api",target).putString("model",name).apply();
                    status.setText("AI · "+name);engine.setText("My AI ⌄");
                    note("अब सीधे "+name+" से पूछें।",false);
                }
                dialog.dismiss();
            }catch(Exception e){base.setError("फ़ोन से खुलने वाला HTTPS पता दें।");}
        });
    }
    void directChat(String text){
        final int turn=++turnId;
        final String target=directBase, name=directModel, key=directKey;
        final org.json.JSONArray history=new org.json.JSONArray(turns);
        draft=text;send.setEnabled(false);interrupt.setVisibility(View.VISIBLE);status.setText("AI · जवाब आ रहा है…");
        tasks.execute(()->{
            HttpsURLConnection c=null;
            String error="नेटवर्क या सर्वर का जवाब जाँचें।";
            try{
                if(turn!=turnId)return;
                JSONObject user=new JSONObject().put("role","user").put("content",text);
                byte[] data=new JSONObject().put("model",name).put("messages",history.put(user)).put("stream",false).toString().getBytes("UTF-8");
                c=(HttpsURLConnection)new URL(target+"/chat/completions").openConnection();
                chatConnection=c;if(turn!=turnId)return;
                c.setInstanceFollowRedirects(false);c.setUseCaches(false);c.setConnectTimeout(10000);c.setReadTimeout(65000);
                c.setRequestMethod("POST");c.setDoOutput(true);c.setFixedLengthStreamingMode(data.length);c.setRequestProperty("Content-Type","application/json");
                if(!key.isEmpty())c.setRequestProperty("Authorization","Bearer "+key);
                try(OutputStream os=c.getOutputStream()){os.write(data);}
                int code=c.getResponseCode();
                if(code!=200){error="HTTP "+code+" · पता, कुंजी और मॉडल जाँचें।";throw new IOException();}
                ByteArrayOutputStream out=new ByteArrayOutputStream();
                try(InputStream ins=c.getInputStream()){
                    byte[] buf=new byte[8192];int n;
                    while((n=ins.read(buf))!=-1){if(turn!=turnId)return;if(out.size()+n>1048576)throw new IOException();out.write(buf,0,n);}
                }
                Object raw=new JSONObject(out.toString("UTF-8")).getJSONArray("choices").getJSONObject(0).getJSONObject("message").get("content");
                if(!(raw instanceof String)||((String)raw).trim().isEmpty())throw new IOException();
                String reply=((String)raw).trim();
                JSONObject assistant=new JSONObject().put("role","assistant").put("content",reply.substring(0,Math.min(4000,reply.length())));
                runOnUiThread(()->{
                    if(turn!=turnId)return;
                    turns.add(user);turns.add(assistant);while(turns.size()>12){turns.remove(0);turns.remove(0);}
                    directDone();answer(reply);
                });
            }catch(Exception e){
                final String msg=e instanceof SocketTimeoutException?"सर्वर ने समय पर जवाब नहीं दिया।":error;
                runOnUiThread(()->{if(turn==turnId){directDone();if(input.length()==0)input.setText(text);note(msg,false);}});
            }finally{if(chatConnection==c)chatConnection=null;if(c!=null)c.disconnect();}
        });
    }
    void directDone(){draft="";send.setEnabled(true);interrupt.setVisibility(View.GONE);status.setText("AI · "+directModel);}

    void ask(String text){
        if(!send.isEnabled()){input.setText(text);return;}
        if(text.matches("(?i)(?:जार्विस |jarvis )?(?:लाइव स्क्रीन|पीसी स्क्रीन|लाइव वीडियो|live screen|show pc screen)(?: दिखाओ| खोलो| चालू करो)?[।!?]?")){
            liveScreen();return;
        }
        String number=QuickMath.routine(text);
        if(number!=null){note(text,true);answer(number);return;}
        if(text.startsWith("https://github.com/")){github(text);return;}
        if(music(text,false))return;
        if(text.matches("(?i)^(open|launch) .+|.+ (खोलो|खोल दो|kholo)$")){
            apps(text.replaceFirst("(?i)^(open|launch) ","").replaceFirst("(?i) (खोलो|खोल दो|kholo)$",""));return;
        }
        note(text,true);
        {
            String s=text.toLowerCase(Locale.ROOT);
            if(s.matches("(what time is it[?]?|time|time batao|समय बताओ|टाइम बताओ|कितने बजे हैं)"))answer(java.text.DateFormat.getTimeInstance().format(new Date()));
            else if(s.matches("(date|तारीख|आज की तारीख)"))answer(java.text.DateFormat.getDateInstance().format(new Date()));
            else if(!directBase.isEmpty())directChat(text);
            else if(token.isEmpty()){input.setText(text);connectDirect(false);}
            else request(false,text);
        }
    }
    void answer(String s){
        note(s,false);
        if(read.isChecked()&&speech!=null){
            int pos=voices.getSelectedItemPosition()-1;
            if(pos>=0&&pos<options.size())speech.setVoice(options.get(pos));else speech.setLanguage(Locale.forLanguageTag(language.getSelectedItemPosition()==0?"hi-IN":"en-IN"));
            speech.speak(s,TextToSpeech.QUEUE_FLUSH,null,"answer");
        }
    }
    HttpsURLConnection openPinned(String target,String fingerprint,String auth,String endpoint)throws Exception{
                SSLContext ctx=SSLContext.getInstance("TLS");
                ctx.init(null,new TrustManager[]{new X509TrustManager(){
                    public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}
                    public void checkClientTrusted(X509Certificate[] chain,String type)throws java.security.cert.CertificateException{throw new java.security.cert.CertificateException();}
                    public void checkServerTrusted(X509Certificate[] chain,String type)throws java.security.cert.CertificateException{
                        try{
                            StringBuilder hash=new StringBuilder();
                            for(byte value:MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded()))hash.append(String.format(Locale.ROOT,"%02x",value&255));
                            if(!hash.toString().equals(fingerprint))throw new GeneralSecurityException();
                        }catch(Exception e){throw new java.security.cert.CertificateException(e);}
                    }
                }},new SecureRandom());
                HttpsURLConnection c=(HttpsURLConnection)new URL(target+endpoint).openConnection(Proxy.NO_PROXY);
                c.setSSLSocketFactory(ctx.getSocketFactory());c.setInstanceFollowRedirects(false);
                c.setConnectTimeout(6500);c.setReadTimeout(115000);c.setDoOutput(true);c.setRequestMethod("POST");
                c.setRequestProperty("Content-Type","application/json");
                if(!auth.isEmpty())c.setRequestProperty("Authorization","Bearer "+auth);
        return c;
    }
    static final String XLSX="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    byte[] pending;
    android.net.Uri source;
    void chooseSheet(){
        if(token.isEmpty()){note("पहले PC जोड़ें।",false);return;}
        try{startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(XLSX),8);}
        catch(ActivityNotFoundException e){note("फ़ाइल पिकर उपलब्ध नहीं है।",false);}
    }
    void sheetDialog(android.net.Uri uri){
        LinearLayout form=new LinearLayout(this);form.setOrientation(LinearLayout.VERTICAL);
        EditText[] fields=new EditText[4];int n=0;
        for(String hint:new String[]{"शीट (खाली रखने पर सक्रिय शीट)","सेल जैसे B2","जोड़ने की राशि जैसे 500","पंक्ति का नाम (वैकल्पिक)"}){
            EditText field=new EditText(this);field.setSingleLine();field.setHint(hint);form.addView(field);fields[n++]=field;
        }
        ScrollView panel=new ScrollView(this);panel.addView(form);
        new AlertDialog.Builder(this).setTitle("Excel कॉपी").setMessage("चुनी हुई पूरी फ़ाइल (3 MB तक) जुड़े PC को भेजी जाएगी। PC पर अनुमति दें।").setView(panel).setNegativeButton("रद्द",null)
        .setPositiveButton("भेजें",(d,w)->{
            org.json.JSONArray meta=new org.json.JSONArray();int j=0;
            for(EditText field:fields){String v=field.getText().toString().trim();meta.put(j++==1?v.toUpperCase(Locale.ROOT):v);}
            upload(uri,android.util.Base64.encodeToString(meta.toString().getBytes(java.nio.charset.StandardCharsets.UTF_8),android.util.Base64.NO_WRAP));
        }).show();
    }
    byte[] bounded(InputStream in,int max)throws IOException{
        ByteArrayOutputStream bytes=new ByteArrayOutputStream();byte[] block=new byte[16384];int n;
        while((n=in.read(block))!=-1){if(n>max-bytes.size())throw new IOException();bytes.write(block,0,n);}
        return bytes.toByteArray();
    }
    void upload(android.net.Uri uri,String meta){
        final int generation=epoch;final String target=url,fingerprint=pin,auth=token;
        note("PC पर अनुरोध जाँचें।",false);
        tasks.submit(()->{
            HttpsURLConnection c=null;
            try{
                byte[] file;
                try(InputStream in=getContentResolver().openInputStream(uri)){file=bounded(in,3000000);}
                if(generation!=epoch)return;
                c=openPinned(target,fingerprint,auth,"/excel");c.setRequestProperty("Content-Type",XLSX);c.setRequestProperty("X-Sheet",meta);c.setFixedLengthStreamingMode(file.length);
                try(OutputStream out=c.getOutputStream()){out.write(file);}
                if(c.getResponseCode()!=200)throw new IOException();
                byte[] result;
                try(InputStream in=c.getInputStream()){result=bounded(in,8000000);}
                runOnUiThread(()->{
                    if(generation!=epoch)return;
                    pending=result;source=uri;
                    try{startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(XLSX).putExtra(Intent.EXTRA_TITLE,"Jarvis-copy.xlsx"),9);}
                    catch(ActivityNotFoundException e){pending=null;note("सेव विकल्प उपलब्ध नहीं है।",false);}
                });
            }catch(Exception e){runOnUiThread(()->{if(generation==epoch)note("कॉपी नहीं बनी। फ़ाइल, सेल, राशि, कनेक्शन और PC अनुमति जाँचें।",false);});}
            finally{if(c!=null)c.disconnect();}
        });
    }
    void request(boolean pair,String s){
        if(!send.isEnabled())return;
        final int turn=++turnId;
        boolean chat=!pair&&!s.equals("clear");
        final String selectedModel=model.isEmpty()&&chat&&(s.length()>800||s.matches("(?is).*(debug|algorithm|analyse|compare|code|तुलना|विश्लेषण|कोड|विस्तार).*"))?expert:model;
        if(chat){draft=s;interrupt.setVisibility(View.VISIBLE);}
        final int generation=epoch;
        final String target=url, fingerprint=pin, auth=token;
        send.setEnabled(false);status.setText("Connecting…");
        tasks.submit(()->{
            if(generation!=epoch||turn!=turnId)return;
            HttpsURLConnection c=null;
            try{
                c=openPinned(target,fingerprint,pair?"":auth,pair?"/pair":"/ask");
                chatConnection=c;if(turn!=turnId)return;
                try(OutputStream out=c.getOutputStream()){out.write(new JSONObject().put(pair?"code":"text",s).put("model",selectedModel).toString().getBytes("UTF-8"));}
                if(c.getResponseCode()!=200)throw new IOException();
                String line;
                try(BufferedReader in=new BufferedReader(new InputStreamReader(c.getInputStream(),"UTF-8"))){line=in.readLine();}
                String result=new JSONObject(line).getString(pair?"token":"answer");
                runOnUiThread(()->{if(generation!=epoch||turn!=turnId)return;draft="";interrupt.setVisibility(View.GONE);send.setEnabled(true);status.setText("PC connected  ·  TLS");if(pair){token=result;preloadModels();note("कनेक्ट हो गया।",false);}else if(!s.equals("clear"))answer(result);});
            }catch(Exception e){runOnUiThread(()->{if(generation==epoch&&turn==turnId){draft="";interrupt.setVisibility(View.GONE);send.setEnabled(true);status.setText("Wi-Fi, समय सीमा और PC जाँचें।");}});}
            finally{if(chatConnection==c)chatConnection=null;if(c!=null)c.disconnect();}
        });
    }
    protected void onDestroy(){if(longMic!=null)longMic.stop();epoch++;turnId++;previews.shutdownNow();tasks.shutdownNow();if(speech!=null){speech.shutdown();speech=null;}super.onDestroy();}
}







