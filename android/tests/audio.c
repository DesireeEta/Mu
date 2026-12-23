#define MU_HOST
#include <fcntl.h>
#include "../native/decode.c"
int main(int argc,char **argv) {
    uint8_t block[16384];
    for(int k=1;k<argc;k++) {
        int fd=open(argv[k],O_RDONLY|O_BINARY);
        Decoder *d=start(fd,1);
        if(!d) {fprintf(stderr,"open failed %s\n",argv[k]);return 1;}
        int n,total=0,nonzero=0;
        while((n=pump(d,block,sizeof block))>0) {
            total+=n;
            for(int i=0;i<n;i++) nonzero+=block[i]!=0;
        }
        printf("%s %d bytes\n",argv[k],total);
        if(n<0||total<370000||total>410000||nonzero<1000) return 2;
        if(!seek_ms(d,1000)||pump(d,block,sizeof block)<=0) return 3;
        release(d);
        close(fd);
    }
    return 0;
}
