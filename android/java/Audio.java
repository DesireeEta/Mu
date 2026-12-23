package io.github.desireeeta.mu;

import android.content.ContentResolver;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import java.io.*;
import java.nio.*;
import java.util.*;
import org.json.*;

final class Audio implements Closeable {
    static { System.loadLibrary("mu"); }
    private static native long open(int fd, boolean play);
    private static native void close(long h);
    private static native byte[] info(long h);
    private static native byte[] picture(long h);
    private static native boolean seek(long h, long pos);
    private static native int read(long h, ByteBuffer buf);

    private final ParcelFileDescriptor file;
    private final long h;
    Audio(ContentResolver resolver,String uri,boolean play) throws IOException {
        file = resolver.openFileDescriptor(Uri.parse(uri),"r");
        if (file == null) throw new IOException();
        h = open(file.getFd(), play);
        if (h == 0) { file.close(); throw new IOException(); }
    }
    @Override public void close() throws IOException { close(h); file.close(); }
    byte[] cover() { return picture(h); }
    int pump(ByteBuffer buffer) { return read(h,buffer); }
    boolean jump(long pos) { return seek(h,pos); }
    JSONObject metadata() throws Exception {
        String[] parts = new String(info(h),"UTF-8").split("\0",-1);
        String[] values = parts[0].split("\t");
        String[] keys = {"duration","rate","kbps","channels","bits","codec","images"};
        JSONObject data = new JSONObject(), tags = new JSONObject();
        for(int i=0;i<keys.length;i++) data.put(keys[i],values[i]);
        for(int i=1;i+1<parts.length;i+=2) {
            String key = parts[i].toLowerCase(Locale.ROOT);
            if(key.startsWith("lyrics") || key.startsWith("unsyncedlyrics") || key.equals("uslt"))
                data.put("lyrics",parts[i+1]);
            else tags.put(key,parts[i+1]);
        }
        return data.put("tags",tags);
    }
}
