package io.github.desireeeta.mu;

import java.nio.ByteBuffer;
import java.util.Arrays;

/** Peaking filters for the decoder's interleaved stereo PCM16, 48 kHz. */
final class TenBand {
    static final int[] HZ={31,62,125,250,500,1000,2000,4000,8000,16000};
    static final int[] FLAT=new int[HZ.length];
    private static final int FADE=480; // 10 ms when changing a band or bypassing
    private Bank bank=new Bank(FLAT), old;
    private int fade;
    private double attenuation=1;

    private static final class Band {
        final double b0,b1,b2,a2;
        final double[] z1=new double[2],z2=new double[2];
        Band(int frequency,int db){
            // RBJ peaking biquad. Q = sqrt(2) for octave-spaced centers.
            double w=2*Math.PI*frequency/48000;
            double a=Math.pow(10,db/40.0);
            double alpha=Math.sin(w)/(2*Math.sqrt(2));
            double norm=1/(1+alpha/a);
            b0=(1+alpha*a)*norm;
            b1=-2*Math.cos(w)*norm;
            b2=(1-alpha*a)*norm;
            a2=(1-alpha/a)*norm;
        }
        double filter(double x,int ch){
            double y=b0*x+z1[ch];
            z1[ch]=b1*(x-y)+z2[ch];
            z2[ch]=b2*x-a2*y;
            return y;
        }
    }
    private static final class Bank {
        final int[] gains;
        final Band[] bands=new Band[HZ.length];
        int count;
        Bank(int[] gains){
            this.gains=gains;
            for(int i=0;i<HZ.length;i++){
                int db=Math.min(12,Math.max(-12,gains[i]));
                if(db!=0)bands[count++]=new Band(HZ[i],db);
            }
        }
        double apply(double x,int ch){
            for(int i=0;i<count;i++)x=bands[i].filter(x,ch);
            return x;
        }
    }

    // One instance per stream. The control thread publishes immutable gain snapshots.
    void process(ByteBuffer pcm,int bytes,int[] gains){
        if(!Arrays.equals(gains,bank.gains)){
            old=bank;
            bank=new Bank(gains);
            fade=FADE;
        }
        if(old==null&&bank.count==0)return;
        for(int p=0;p+4<=bytes;p+=4){
            double l=pcm.getShort(p),r=pcm.getShort(p+2);
            double x=bank.apply(l,0),y=bank.apply(r,1);
            if(old!=null){
                double mix=(double)fade/FADE;
                x+=mix*(old.apply(l,0)-x);
                y+=mix*(old.apply(r,1)-y);
                if(--fade==0)old=null;
            }
            // Limit both channels together and release smoothly after a boosted peak.
            double peak=Math.max(Math.abs(x),Math.abs(y));
            attenuation=Math.min(attenuation+(1-attenuation)*0.00025,32767/Math.max(1,peak));
            pcm.putShort(p,(short)Math.round(x*attenuation));
            pcm.putShort(p+2,(short)Math.round(y*attenuation));
            if(old==null&&bank.count==0){attenuation=1;return;}
        }
    }
}
