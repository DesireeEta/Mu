package io.github.desireeeta.mu;

import java.nio.ByteBuffer;
import java.util.Arrays;

// 1024-point Hann window, measured before app volume is applied.
final class Spectrum {
    private static final int N=1024;
    private final double[] re=new double[N], im=new double[N], window=new double[N];
    Spectrum() {
        for(int i=0;i<N;i++) window[i]=(.5-.5*Math.cos(2*Math.PI*i/(N-1)))/65536;
    }
    int[] levels(ByteBuffer pcm,int bytes) {
        int[] bands=new int[32];
        Arrays.fill(im,0);
        for(int i=0;i<N;i++) re[Integer.reverse(i)>>>22] =
            i*4+4<=bytes ? (pcm.getShort(i*4)+pcm.getShort(i*4+2))*window[i] : 0;
        for(int n=2;n<=N;n*=2) {
            for(int i=0;i<n/2;i++) {
                double angle=-2*Math.PI*i/n, c=Math.cos(angle),s=Math.sin(angle);
                for(int j=i;j<N;j+=n) {
                    int k=j+n/2;
                    double a=re[k]*c-im[k]*s,b=im[k]*c+re[k]*s;
                    re[k]=re[j]-a; im[k]=im[j]-b;
                    re[j]+=a; im[j]+=b;
                }
            }
        }
        for(int i=1;i<=440;i++){
            int k=(int)(31*Math.log(1+i/5.0)/Math.log(89));
            double db=20*Math.log10(1e-6+Math.hypot(re[i],im[i])/256);
            bands[k]=Math.max(bands[k],Math.min(100,(int)((db+72)*100/72)));
        }
        return bands;
    }
}
