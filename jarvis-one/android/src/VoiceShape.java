package in.omega.jarvis.one;

import java.util.Arrays;

/** 16 kHz mono. Acoustic similarity is a display hint, never authentication. */
final class VoiceShape {
    static final int BLOCK=320;
    double floor=90;
    int consecutive=0;
    static double level(short[] a,int n){
        double energy=0;
        for(int i=0;i<n;i++)energy+=(double)a[i]*a[i];
        return Math.sqrt(energy/Math.max(n,1));
    }
    boolean speech(short[] a,int n){
        double rms=level(a,n);
        boolean over=rms>Math.max(155,2.7*floor);
        if(!over)floor=.96*floor+.04*Math.min(2500,rms);
        consecutive=over?consecutive+1:0;
        return consecutive>=3;
    }
    static double[] profile(short[] pcm,int count){
        double[] sig=new double[16],pitch=new double[500];
        int frames=0,voiced=0;
        for(int pos=0;pos+640<=count&&frames<500;pos+=480){
            double energy=0;
            for(int j=0;j<640;j+=2){double x=pcm[pos+j];energy+=x*x;}
            if(energy<320*160*160)continue;
            double peak=0;int best=0;
            for(int lag=24;lag<=112;lag++){
                double cross=0,aa=0,bb=0;
                for(int j=0;j<400;j+=2){
                    double a=pcm[pos+j],b=pcm[pos+j+2*lag];cross+=a*b;aa+=a*a;bb+=b*b;
                }
                double score=cross/Math.sqrt(aa*bb+1)-lag*.0008;
                if(score>peak){peak=score;best=lag;}
            }
            if(peak<.38)continue;
            pitch[voiced++]=8000.0/best;
            double[] band=new double[20];double sum=0;
            for(int k=0;k<band.length;k++){
                double freq=170*Math.pow(1.205,k),coef=2*Math.cos(2*Math.PI*freq/16000);
                double u=0,v=0;
                for(int j=0;j<512;j++){
                    double y=pcm[pos+j]+coef*u-v;v=u;u=y;
                }
                band[k]=Math.log(1+Math.max(0,u*u+v*v-coef*u*v)/energy);
                sum+=band[k];
            }
            for(int j=1;j<sig.length;j++){
                for(int k=0;k<band.length;k++)sig[j]+=(band[k]-sum/20)*Math.cos(Math.PI*j*(k+.5)/20);
            }
            frames++;
        }
        if(voiced<12)return null;
        Arrays.sort(pitch,0,voiced);sig[0]=pitch[voiced/2];
        double norm=0;
        for(int i=1;i<sig.length;i++)norm+=sig[i]*sig[i];
        for(int i=1;i<sig.length;i++)sig[i]/=Math.sqrt(norm+1e-9);
        return sig;
    }
    // Reject a short sample or an obvious change of speaker during enrollment.
    static double[] enroll(short[] pcm,int count){
        if(count<32000)return null;
        double[] a=profile(pcm,count/2);
        double[] b=profile(Arrays.copyOfRange(pcm,count/2,count),count-count/2);
        if(a==null||b==null||compare(a,b).equals("अलग आवाज़ संभव"))return null;
        return profile(pcm,count);
    }
    // Three independent samples per session. Do not train from unverified commands.
    static final class Samples {
        private final double[][] voices=new double[3][];
        int count;
        boolean add(double[] sample){
            if(sample==null||count>=voices.length)return false;
            for(int i=0;i<count;i++)if(!compare(voices[i],sample).equals("आपसे मिलती आवाज़"))return false;
            voices[count++]=sample.clone();
            return true;
        }
        String match(double[] sample){
            int yes=0,no=0;
            for(int i=0;i<count;i++){
                String x=compare(voices[i],sample);
                if(x.equals("आपसे मिलती आवाज़"))yes++;
                if(x.equals("अलग आवाज़ संभव"))no++;
            }
            if(count>0&&yes>count/2&&no==0)return "आपसे मिलती आवाज़";
            return no>count/2?"अलग आवाज़ संभव":"अनिश्चित";
        }
    }
    static String compare(double[] base,double[] sample){
        if(base==null||sample==null)return "अनिश्चित";
        double cosine=0;
        for(int i=1;i<base.length;i++)cosine+=base[i]*sample[i];
        double gap=Math.abs(Math.log(base[0]/sample[0]));
        if(gap<.19&&cosine>.83)return "आपसे मिलती आवाज़";
        if(gap>.34||cosine<.55)return "अलग आवाज़ संभव";
        return "अनिश्चित";
    }
}
