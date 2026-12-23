// Caller owns the fd. Restrict demuxing to local audio containers.
#include <stdint.h>
#include <errno.h>
#include <unistd.h>
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavutil/avutil.h>
#include <libswresample/swresample.h>

typedef struct {
    int fd, stream, eof;
    int64_t skip_to;
    AVIOContext *io;
    AVFormatContext *fmt;
    AVCodecContext *codec;
    AVFrame *frame;
    AVPacket *pkt;
    SwrContext *swr;
} Decoder;

static int take(void *p, uint8_t *buf, int size) {
    int n = read(((Decoder*)p)->fd, buf, size);
    return n > 0 ? n : (n == 0 ? AVERROR_EOF : AVERROR(errno));
}
static int64_t jump(void *p, int64_t offset, int mode) {
    int fd = ((Decoder*)p)->fd;
    mode &= ~AVSEEK_FORCE;
    if (mode == AVSEEK_SIZE) {
        int64_t cur = lseek(fd, 0, SEEK_CUR);
        int64_t end = lseek(fd, 0, SEEK_END);
        if (cur >= 0) lseek(fd, cur, SEEK_SET);
        return end;
    }
    return lseek(fd, offset, mode);
}
static void release(Decoder *d) {
    if (!d) return;
    av_packet_free(&d->pkt);
    av_frame_free(&d->frame);
    swr_free(&d->swr);
    avcodec_free_context(&d->codec);
    avformat_close_input(&d->fmt);
    if (d->io) av_freep(&d->io->buffer);
    avio_context_free(&d->io);
    av_free(d);
}
static Decoder *start(int fd, int playback) {
    Decoder *d = av_mallocz(sizeof(*d));
    if (!d) return NULL;
    d->fd = fd;
    d->skip_to = -1;
    uint8_t *buf = av_malloc(65536);
    if (!buf) goto fail;
    d->io = avio_alloc_context(buf, 65536, 0, d, take, NULL, jump);
    if (!d->io) { av_free(buf); goto fail; }
    if (lseek(fd, 0, SEEK_SET) < 0) d->io->seekable = 0;
    d->fmt = avformat_alloc_context();
    if (!d->fmt) goto fail;
    d->fmt->pb = d->io;
    d->fmt->flags |= AVFMT_FLAG_CUSTOM_IO;
    d->fmt->format_whitelist = av_strdup("mp3,flac,wav,mov,mp4,m4a,3gp,3g2,mj2,asf,aiff,aac,ogg");
    d->fmt->protocol_whitelist = av_strdup("none");
    if (avformat_open_input(&d->fmt, NULL, NULL, NULL) < 0 ||
        avformat_find_stream_info(d->fmt, NULL) < 0) goto fail;
    const AVCodec *decoder = NULL;
    d->stream = av_find_best_stream(d->fmt, AVMEDIA_TYPE_AUDIO, -1, -1, &decoder, 0);
    if (d->stream < 0) goto fail;
    if (!playback) return d;
    d->codec = avcodec_alloc_context3(decoder);
    if (!d->codec || avcodec_parameters_to_context(d->codec, d->fmt->streams[d->stream]->codecpar) < 0 ||
        avcodec_open2(d->codec, decoder, NULL) < 0) goto fail;
    AVChannelLayout stereo = AV_CHANNEL_LAYOUT_STEREO;
    if (swr_alloc_set_opts2(&d->swr, &stereo, AV_SAMPLE_FMT_S16, 48000,
        &d->codec->ch_layout, d->codec->sample_fmt, d->codec->sample_rate, 0, NULL) < 0 ||
        swr_init(d->swr) < 0) goto fail;
    d->frame = av_frame_alloc();
    d->pkt = av_packet_alloc();
    if (!d->frame || !d->pkt) goto fail;
    return d;
fail:
    release(d);
    return NULL;
}
static int seek_ms(Decoder *d, int64_t ms) {
    AVStream *s = d->fmt->streams[d->stream];
    int64_t target = av_rescale_q(ms, (AVRational){1,1000}, s->time_base);
    if (s->start_time != AV_NOPTS_VALUE) target += s->start_time;
    if (av_seek_frame(d->fmt, d->stream, target, AVSEEK_FLAG_BACKWARD) < 0) return 0;
    avcodec_flush_buffers(d->codec);
    swr_close(d->swr);
    d->eof = 0;
    d->skip_to = target;
    return swr_init(d->swr) >= 0;
}
// Return bytes of 48 kHz stereo PCM. Preserve buffered samples even for large FLAC frames.
static int pump(Decoder *d, uint8_t *out, int capacity) {
    int frames = capacity/4;
    if (swr_get_delay(d->swr, 48000) >= frames) {
        const uint8_t *empty[1] = {NULL};
        int n = swr_convert(d->swr, &out, frames, empty, 0);
        if (n != 0) return n*4;
    }
    for (;;) {
        AVFrame *f = d->frame;
        int r = avcodec_receive_frame(d->codec, f);
        if (r == AVERROR_EOF) return swr_convert(d->swr, &out, frames, NULL, 0)*4;
        if (r == AVERROR(EAGAIN) && !d->eof) {
            AVPacket *p = d->pkt;
            do {
                av_packet_unref(p);
                r = av_read_frame(d->fmt, p);
            } while (r >= 0 && p->stream_index != d->stream);
            d->eof = r < 0;
            r = avcodec_send_packet(d->codec, d->eof ? NULL : p);
            av_packet_unref(p);
            if (r < 0) return -1;
            continue;
        }
        if (r < 0) return -1;
        int skip = 0;
        if (d->skip_to >= 0 && f->best_effort_timestamp != AV_NOPTS_VALUE) {
            int64_t delta = av_rescale_q(d->skip_to - f->best_effort_timestamp,
                d->fmt->streams[d->stream]->time_base, (AVRational){1,f->sample_rate});
            if (delta >= f->nb_samples) continue;
            if (delta > 0) skip = (int)delta;
        }
        d->skip_to = -1;
        const uint8_t *planes[64];
        int planar = av_sample_fmt_is_planar(f->format);
        int stride = av_get_bytes_per_sample(f->format) * (planar ? 1 : f->ch_layout.nb_channels);
        int count = planar ? f->ch_layout.nb_channels : 1;
        if (count > 64 || count <= 0) return -1;
        for (int i = 0; i < count; i++) planes[i] = f->extended_data[i] + skip*stride;
        int n = swr_convert(d->swr, &out, frames, planes, f->nb_samples - skip);
        if (n != 0) return n*4;
    }
}

#ifndef MU_HOST
#include <jni.h>
#define JNI(name) Java_io_github_desireeeta_mu_Audio_##name
JNIEXPORT jlong JNICALL JNI(open)(JNIEnv *e,jclass c,jint fd,jboolean play) {
    return (intptr_t)start(fd,play);
}
JNIEXPORT void JNICALL JNI(close)(JNIEnv *e,jclass c,jlong h) { release((Decoder*)(intptr_t)h); }
JNIEXPORT jboolean JNICALL JNI(seek)(JNIEnv *e,jclass c,jlong h,jlong pos) { return seek_ms((Decoder*)(intptr_t)h,pos); }
JNIEXPORT jint JNICALL JNI(read)(JNIEnv *e,jclass c,jlong h,jobject buffer) {
    return pump((Decoder*)(intptr_t)h, (*e)->GetDirectBufferAddress(e,buffer), (*e)->GetDirectBufferCapacity(e,buffer));
}
static jbyteArray bytes(JNIEnv *e, const void *p, int size) {
    jbyteArray b = (*e)->NewByteArray(e,size);
    if (b) (*e)->SetByteArrayRegion(e,b,0,size,p);
    return b;
}
JNIEXPORT jbyteArray JNICALL JNI(picture)(JNIEnv *e,jclass c,jlong h) {
    Decoder *d = (Decoder*)(intptr_t)h;
    for (unsigned i=0; i<d->fmt->nb_streams; i++) {
        AVPacket *p = &d->fmt->streams[i]->attached_pic;
        if (p->size>0 && p->size<=16000000) return bytes(e,p->data,p->size);
    }
    return NULL;
}
JNIEXPORT jbyteArray JNICALL JNI(info)(JNIEnv *e,jclass c,jlong h) {
    Decoder *d = (Decoder*)(intptr_t)h;
    AVFormatContext *m = d->fmt;
    AVStream *s = m->streams[d->stream];
    AVCodecParameters *a = s->codecpar;
    int bits = a->bits_per_raw_sample ? a->bits_per_raw_sample : a->bits_per_coded_sample;
    char stats[512];
    int images=0;
    for (unsigned i=0; i<m->nb_streams; i++) if (m->streams[i]->attached_pic.size>0) images++;
    snprintf(stats,sizeof(stats),"%lld\t%d\t%lld\t%d\t%d\t%s\t%d",
        (long long)(m->duration>0 ? m->duration/1000 : 0), a->sample_rate,
        (long long)((a->bit_rate>0?a->bit_rate:m->bit_rate)/1000), a->ch_layout.nb_channels,
        bits, avcodec_get_name(a->codec_id), images);
    AVIOContext *buf = NULL;
    if (avio_open_dyn_buf(&buf)<0) return NULL;
    avio_write(buf,(uint8_t*)stats,strlen(stats)+1);
    for (int i=0; i<2; i++) {
        const AVDictionaryEntry *v=NULL;
        while ((v=av_dict_iterate(i?s->metadata:m->metadata,v)) && avio_tell(buf)<2000000) {
            if (strlen(v->key)>512 || strlen(v->value)>2000000) continue;
            avio_write(buf,(uint8_t*)v->key,strlen(v->key)+1);
            avio_write(buf,(uint8_t*)v->value,strlen(v->value)+1);
        }
    }
    uint8_t *data=NULL;
    int n=avio_close_dyn_buf(buf,&data);
    jbyteArray result = n>0 ? bytes(e,data,n) : NULL;
    av_free(data);
    return result;
}
#endif
