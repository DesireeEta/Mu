package io.github.desireeeta.mu;

import java.nio.*;

public class TenBandTest {
    static ByteBuffer pcm=ByteBuffer.allocateDirect(48000*4).order(ByteOrder.nativeOrder());
    static void tone(int frequency,int amplitude){
        for(int i=0;i<48000;i++){
            pcm.putShort(i*4,(short)Math.round(amplitude*Math.sin(2*Math.PI*i*frequency/48000)));
            pcm.putShort(i*4+2,(short)0);
        }
    }
    static double energy(){
        double e=0;
        for(int i=24000;i<48000;i++){
            double value=pcm.getShort(4*i);
            if(pcm.getShort(4*i+2)!=0)throw new AssertionError("channel bleed");
            e+=value*value;
        }
        return e;
    }
    public static void main(String[] args){
        TenBand eq=new TenBand();
        for(int n=0;n<10;n++){
            int hz=TenBand.HZ[n];
            for(int gain:new int[]{-12,-6,0,6,12}){
                int[] bands=new int[10];
                bands[n]=gain;
                tone(hz,3500);
                double before=energy();
                eq.process(pcm,pcm.capacity(),bands);
                double measured=10*Math.log10(energy()/before);
                if(Math.abs(measured-gain)>.02)throw new AssertionError(hz+" "+gain+" "+measured);
            }
        }
        int[] loud=new int[10];
        java.util.Arrays.fill(loud,12);
        tone(1000,31000);
        eq.process(pcm,pcm.capacity(),loud);
        if(energy()<1e12)throw new AssertionError("peak limiting");
        eq.process(pcm,pcm.capacity(),TenBand.FLAT);
        tone(4000,18000);
        int hash=pcm.hashCode();
        eq.process(pcm,pcm.capacity(),TenBand.FLAT);
        if(pcm.hashCode()!=hash||pcm.position()!=0)throw new AssertionError("bypass");
        System.out.println("50 response checks within 0.02 dB, stereo isolation, peak limiting and flat bypass passed");
    }
}
