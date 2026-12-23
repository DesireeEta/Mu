package io.github.desireeeta.mu;

import android.app.*;
import android.content.*;
import android.media.*;
import android.media.session.*;
import android.os.*;
import java.nio.*;
import java.util.*;
import java.util.concurrent.*;
import org.json.*;

public final class Player extends Service {
    static volatile Player instance;
    private SharedPreferences prefs;
    private AudioManager manager;
    private AudioFocusRequest focus;
    private MediaSession session;
    private PowerManager.WakeLock wake;
    private final Handler main=new Handler(Looper.getMainLooper());
    private final ExecutorService output=Executors.newSingleThreadExecutor();
    private final AudioAttributes attrs=new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA)
        .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build();
    private volatile JSONArray queue=new JSONArray();
    private volatile int index;
    private int failures;
    private volatile int generation;
    private volatile boolean playing;
    private boolean foreground, resume, background=true;
    private volatile int[] gains=TenBand.FLAT;
    private int[] savedGains=TenBand.FLAT;
    private volatile float volume;
    private volatile boolean syncVolume;
    private static final int MUSIC=AudioManager.STREAM_MUSIC;
    private volatile long position;
    private volatile int[] levels=new int[32];
    private volatile String error="";
    private String mode="RepeatAll";
    private final BroadcastReceiver noisy=new BroadcastReceiver(){
        public void onReceive(Context context,Intent intent){ pause(false); }
    };
    private JSONObject current(){return queue.optJSONObject(index);}
    private long duration(){return current()==null?0:current().optLong("duration");}
    private String id(){return current()==null?"":current().optString("id");}
    @Override public IBinder onBind(Intent i){return null;}
    @Override public void onCreate(){
        super.onCreate();
        prefs=getSharedPreferences("playback",MODE_PRIVATE);
        try{queue=new JSONArray(prefs.getString("queue","[]"));}catch(Exception ignored){}
        index=prefs.getInt("index",0);
        position=prefs.getLong("position",0);
        volume=prefs.getFloat("volume",.45f);
        syncVolume=prefs.getBoolean("syncVolume",false);
        mode=prefs.getString("mode","RepeatAll");
        try{savedGains=gains=readGains(new JSONArray(prefs.getString("eq","[]")));}
        catch(JSONException ignored){}
        manager=getSystemService(AudioManager.class);
        focus=new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(attrs)
            .setOnAudioFocusChangeListener(change->{
                if(change==AudioManager.AUDIOFOCUS_GAIN){if(resume) play();}
                else if(change==AudioManager.AUDIOFOCUS_LOSS) pause(false);
                else if(playing) pause(true);
            },main).build();
        wake=getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,"mu:play");
        session=new MediaSession(this,"μ");
        session.setCallback(new MediaSession.Callback(){
            public void onPlay(){ play(); }
            public void onPause(){ pause(false); }
            public void onStop(){ stop(); }
            public void onSkipToPrevious(){ next(-1,false); }
            public void onSkipToNext(){ next(1,false); }
            public void onSeekTo(long ms){ seek(ms); }
        },main);
        session.setSessionActivity(openApp());
        getSystemService(NotificationManager.class).createNotificationChannel(
            new NotificationChannel("music","μ",NotificationManager.IMPORTANCE_LOW));
        IntentFilter filter=new IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY);
        if(Build.VERSION.SDK_INT>=33) registerReceiver(noisy,filter,RECEIVER_NOT_EXPORTED);
        else registerReceiver(noisy,filter);
        instance=this;
        main.postDelayed(new Runnable(){public void run(){
            if(playing) save();
            main.postDelayed(this,5000);
        }},5000);
    }
    @Override public int onStartCommand(Intent i,int flags,int startId){
        if(i!=null && i.getAction()!=null) command(i.getAction(),new JSONObject());
        return START_NOT_STICKY;
    }
    @Override public void onTaskRemoved(Intent intent){
        if(!playing || !background) stop();
    }
    @Override public void onDestroy(){
        instance=null;
        session.setActive(false);
        pause(false);
        getSystemService(NotificationManager.class).cancel(1);
        main.removeCallbacksAndMessages(null);
        output.shutdownNow();
        unregisterReceiver(noisy);
        session.release();
        super.onDestroy();
    }
    private static int[] readGains(JSONArray values){
        if(values==null||values.length()!=TenBand.HZ.length)return TenBand.FLAT;
        int[] next=new int[TenBand.HZ.length];
        for(int i=0;i<next.length;i++)next[i]=Math.max(-12,Math.min(12,values.optInt(i)));
        return next;
    }
    void endPreview(){gains=savedGains;}
    void command(String op,JSONObject data){
        switch(op){
            case "queue":
            case "sync":
                JSONArray items=data.optJSONArray("items");
                if(items==null)return;
                String old=id();
                queue=items;
                index=data.optInt("index");
                boolean same=old.equals(id());
                if(op.equals("queue")||!same) {
                    generation++;
                    position=0;
                    failures=0;
                }
                prefs.edit().putString("queue",queue.toString()).apply();
                if(current()==null) pause(false);
                else if(op.equals("queue")||(!same && playing)) play();
                else { save(); publish(); }
                break;
            case "toggle": if(playing)pause(false);else play();break;
            case "prev": next(-1,false);break;
            case "next": next(1,false);break;
            case "seek": seek(data.optLong("ms"));break;
            case "previewEq": gains=readGains(data.optJSONArray("eq")); break;
            case "settings":
                if(data.has("eq")){
                    savedGains=gains=readGains(data.optJSONArray("eq"));
                    prefs.edit().putString("eq",data.optJSONArray("eq").toString()).apply();
                }
                mode=data.optString("mode","RepeatAll");
                background=data.optBoolean("background",true);
                volume=(float)Math.max(0,Math.min(1,data.optDouble("volume",.45)));
                syncVolume=data.optBoolean("syncVolume",false);
                save(); break;
            case "mediaVolume": changeMediaVolume(data); break;
            case "hidden": if(!background)pause(false); break;
            case "stop": stop(); break;
        }
    }
    // Only a user gesture can write the system stream. Switching modes just changes our gain.
    private void changeMediaVolume(JSONObject data){
        if(!syncVolume)return;
        try{
            if(manager.isVolumeFixed()){error="FixedVolume";return;}
            if(data.has("mute")){
                manager.adjustStreamVolume(MUSIC,data.getBoolean("mute")?
                    AudioManager.ADJUST_MUTE:AudioManager.ADJUST_UNMUTE,0);
            }else{
                int min=manager.getStreamMinVolume(MUSIC),max=manager.getStreamMaxVolume(MUSIC);
                int level=Math.max(min,Math.min(max,data.getInt("value")));
                manager.setStreamVolume(MUSIC,level,0);
            }
        }catch(Exception e){error="FixedVolume";}
    }
    String mediaVolume(){
        if(!syncVolume)return "{}";
        try{
            return new JSONObject().put("min",manager.getStreamMinVolume(MUSIC))
                .put("max",manager.getStreamMaxVolume(MUSIC)).put("value",manager.getStreamVolume(MUSIC))
                .put("muted",manager.isStreamMute(MUSIC)).put("fixed",manager.isVolumeFixed()).toString();
        }catch(Exception e){return "{\"fixed\":true}";}
    }
    String status(){
        try{
            JSONObject result=new JSONObject().put("id",id()).put("pos",position).put("playing",playing)
                .put("levels",new JSONArray(levels)).put("error",error);
            error="";
            return result.toString();
        } catch(Exception ignored){return "{}";}
    }
    private void save(){
        prefs.edit().putInt("index",index).putLong("position",position).putString("mode",mode)
            .putFloat("volume",volume).putBoolean("syncVolume",syncVolume).apply();
    }
    private void stop(){
        pause(false);
        stopForeground(STOP_FOREGROUND_REMOVE);
        getSystemService(NotificationManager.class).cancel(1);
        session.setActive(false);
        if(!Main.visible)stopSelf();
    }
    private void pause(boolean transientLoss){
        generation++;
        playing=false;
        resume=transientLoss;
        if(!resume) manager.abandonAudioFocusRequest(focus);
        if(wake.isHeld())wake.release();
        levels=new int[32];
        save();
        publish();
        if(foreground){
            stopForeground(STOP_FOREGROUND_DETACH);
            foreground=false;
        }
    }
    private void seek(long ms){
        generation++;
        position=Math.min(Math.max(0,ms),Math.max(0,duration()-1));
        if(playing) play();
        else {save();publish();}
    }
    private void next(int direction,boolean end){
        int n=queue.length();
        if(n==0)return;
        generation++;
        position=0;
        if("Shuffle".equals(mode)&&n>1)index=(index+1+new Random().nextInt(n-1))%n;
        else if(end && "Sequential".equals(mode)&&index==n-1){pause(false);return;}
        else if(!end || !"RepeatOne".equals(mode))index=(index+direction+n)%n;
        play();
    }
    private void play(){
        if(current()==null)return;
        resume=false;
        playing=true;
        try{
            publish();
            if(manager.requestAudioFocus(focus)!=AudioManager.AUDIOFOCUS_REQUEST_GRANTED)throw new IllegalStateException();
        }catch(Exception e){error="Interrupted";pause(false);return;}
        if(!wake.isHeld())wake.acquire();
        int token=++generation;
        String uri=current().optString("uri");
        long offset=position;
        save();
        output.execute(()->stream(token,uri,offset));
    }
    private void stream(int token,String uri,long offset){
        if(generation!=token)return;
        AudioTrack sink=null;
        boolean sound=false;
        try(Audio track=new Audio(getContentResolver(),uri,true)){
            if(offset>0&&!track.jump(offset)){offset=0;error="SeekError";}
            int size=Math.max(16384,AudioTrack.getMinBufferSize(48000,AudioFormat.CHANNEL_OUT_STEREO,AudioFormat.ENCODING_PCM_16BIT));
            sink=new AudioTrack.Builder().setAudioAttributes(attrs).setBufferSizeInBytes(size)
                .setAudioFormat(new AudioFormat.Builder().setSampleRate(48000).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT).build()).build();
            ByteBuffer pcm=ByteBuffer.allocateDirect(8192).order(ByteOrder.nativeOrder());
            Spectrum fft=new Spectrum();
            TenBand equalizer=new TenBand();
            long frames=0;
            if(generation!=token)return;
            sink.setVolume(syncVolume?1f:volume);
            sink.play();
            while(generation==token){
                pcm.clear();
                int n=track.pump(pcm);
                if(n<0)throw new IllegalStateException();
                if(n==0)break;
                if(generation!=token)return;
                equalizer.process(pcm,n,gains);
                if(Main.visible)levels=fft.levels(pcm,n);
                sink.setVolume(syncVolume?1f:volume);
                while(pcm.position()<n && generation==token){
                    int written=sink.write(pcm,n-pcm.position(),AudioTrack.WRITE_BLOCKING);
                    if(written<=0)throw new IllegalStateException();
                    frames+=written/4;
                }
                if(generation!=token)return;
                sound=true;
                position=offset+Integer.toUnsignedLong(sink.getPlaybackHeadPosition())/48;
            }
            long deadline=SystemClock.elapsedRealtime()+1200;
            while(generation==token && Integer.toUnsignedLong(sink.getPlaybackHeadPosition())<frames && SystemClock.elapsedRealtime()<deadline)
                Thread.sleep(8);
            if(!sound)throw new IllegalStateException();
            main.post(()->{if(generation==token){failures=0;next(1,true);}});
        }catch(Exception e){
            main.post(()->{
                if(generation!=token)return;
                error="PlayError";
                if(++failures>=queue.length()){failures=0;pause(false);}
                else next(1,false);
            });
        }finally{
            if(sink!=null){try{sink.pause();sink.flush();}catch(Exception ignored){}sink.release();}
        }
    }
    private PendingIntent openApp(){
        return PendingIntent.getActivity(this,0,new Intent(this,Main.class).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP|Intent.FLAG_ACTIVITY_CLEAR_TOP),PendingIntent.FLAG_IMMUTABLE);
    }
    private Notification.Action action(int icon,String op,String label){
        PendingIntent intent=PendingIntent.getService(this,0,new Intent(this,Player.class).setAction(op),PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Action.Builder(icon,label,intent).build();
    }
    private void publish(){
        JSONObject t=current();
        if(t==null){session.setActive(false);getSystemService(NotificationManager.class).cancel(1);return;}
        String title=t.optString("title"), artist=t.optString("artist");
        session.setMetadata(new MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_TITLE,title)
            .putString(MediaMetadata.METADATA_KEY_ARTIST,artist).putLong(MediaMetadata.METADATA_KEY_DURATION,duration()).build());
        session.setPlaybackState(new PlaybackState.Builder()
            .setActions(PlaybackState.ACTION_PLAY_PAUSE|PlaybackState.ACTION_PLAY|PlaybackState.ACTION_PAUSE|
                PlaybackState.ACTION_SKIP_TO_NEXT|PlaybackState.ACTION_SKIP_TO_PREVIOUS|PlaybackState.ACTION_SEEK_TO|PlaybackState.ACTION_STOP)
            .setState(playing?PlaybackState.STATE_PLAYING:PlaybackState.STATE_PAUSED,position,playing?1f:0f).build());
        if(playing)session.setActive(true);
        if(!session.isActive())return;
        Notification note=new Notification.Builder(this,"music").setContentTitle(title).setContentText(artist)
            .setSmallIcon(R.drawable.wave).setContentIntent(openApp()).setOngoing(playing).setOnlyAlertOnce(true)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
            .addAction(action(android.R.drawable.ic_media_previous,"prev","⏮"))
            .addAction(action(playing?android.R.drawable.ic_media_pause:android.R.drawable.ic_media_play,"toggle",playing?"Ⅱ":"▷"))
            .addAction(action(android.R.drawable.ic_media_next,"next","⏭"))
            .addAction(action(android.R.drawable.ic_menu_close_clear_cancel,"stop","×"))
            .setStyle(new Notification.MediaStyle().setMediaSession(session.getSessionToken()).setShowActionsInCompactView(0,1,2)).build();
        if(playing&&!foreground){startForeground(1,note);foreground=true;}
        else getSystemService(NotificationManager.class).notify(1,note);
    }
}
