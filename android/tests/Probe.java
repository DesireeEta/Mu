package io.github.desireeeta.mu;

import android.app.*;
import android.content.*;
import android.database.*;
import android.media.session.*;
import android.media.AudioManager;
import android.os.*;
import android.provider.*;
import android.provider.DocumentsContract.Document;
import android.view.*;
import android.webkit.WebView;
import java.io.*;
import java.util.concurrent.*;
import java.lang.reflect.Field;
import org.json.*;

// Compiled only in the isolated .checks application.
public final class Probe extends Instrumentation {
    private static final String pkg="io.github.desireeeta.mu.checks";
    private static final String[] formats={"wav","flac","mp3","aiff","m4a","wma"};
    private WebView view;
    private Activity activity;
    private StringBuilder results=new StringBuilder();

    public static final class Docs extends DocumentsProvider {
        private static final String[] columns={Document.COLUMN_DOCUMENT_ID,Document.COLUMN_DISPLAY_NAME,Document.COLUMN_MIME_TYPE,
            Document.COLUMN_SIZE,Document.COLUMN_LAST_MODIFIED,Document.COLUMN_FLAGS};
        @Override public boolean onCreate(){return true;}
        private void entry(MatrixCursor c,String name){
            MatrixCursor.RowBuilder row=c.newRow();
            for(String col:c.getColumnNames()){
                switch(col){
                    case Document.COLUMN_DOCUMENT_ID:case Document.COLUMN_DISPLAY_NAME:row.add(name);break;
                    case Document.COLUMN_MIME_TYPE:row.add(name.equals("test")?Document.MIME_TYPE_DIR:"audio/*");break;
                    case Document.COLUMN_SIZE:row.add(new File(getContext().getCacheDir(),name).length());break;
                    default:row.add(0);
                }
            }
        }
        @Override public Cursor queryRoots(String[] projection){return new MatrixCursor(new String[]{"root_id"});}
        @Override public Cursor queryDocument(String id,String[] projection){
            MatrixCursor c=new MatrixCursor(projection==null?columns:projection);
            entry(c,id);return c;
        }
        @Override public Cursor queryChildDocuments(String id,String[] projection,String order){
            MatrixCursor c=new MatrixCursor(projection==null?columns:projection);
            for(String x:formats)entry(c,"tone."+x);
            entry(c,"tone.lrc");
            return c;
        }
        @Override public ParcelFileDescriptor openDocument(String id,String mode,CancellationSignal signal)throws FileNotFoundException{
            if(!id.matches("tone\\.(wav|mp3|flac|aiff|wma|m4a|lrc)"))throw new FileNotFoundException();
            return ParcelFileDescriptor.open(new File(getContext().getCacheDir(),id),ParcelFileDescriptor.MODE_READ_ONLY);
        }
        @Override public boolean isChildDocument(String parent,String id){return parent.equals("test");}
    }
    private boolean checkMedia;
    @Override public void onCreate(Bundle args){
        super.onCreate(args);
        checkMedia=args!=null&&"lower-restore".equals(args.getString("media"));
        start();
    }
    private void checkVolume(Context ctx)throws Exception{
        AudioManager audio=ctx.getSystemService(AudioManager.class);
        int music=AudioManager.STREAM_MUSIC;
        int original=audio.getStreamVolume(music);
        js("act('settings');$('syncVolume').click();act('save');act('details');act('volume')");
        waitFor("db.settings.syncVolume&&+$('volume').value==="+original+"&&!$('overlay').hidden");
        if(checkMedia&&!audio.isMusicActive()&&!audio.isVolumeFixed()&&!audio.isStreamMute(music)
            &&original>audio.getStreamMinVolume(music)){
            try{
                js("$('volume').value="+(original-1)+";$('volume').dispatchEvent(new Event('input',{bubbles:true}))");
                for(int i=0;i<20&&audio.getStreamVolume(music)==original;i++)Thread.sleep(50);
                if(audio.getStreamVolume(music)!=original-1)throw new Exception("Volume write not reflected");
                waitFor("+$('volume').value==="+(original-1));
            }finally{
                if(audio.getStreamVolume(music)==original-1)audio.setStreamVolume(music,original,0);
            }
            waitFor("+$('volume').value==="+original);
            if(audio.getStreamVolume(music)!=original)throw new Exception("Check media volume");
            note("System media volume down one step, restored and reflected by slider");
        }else note("Read-only system volume check");
        js("back();act('settings');$('syncVolume').click();act('save');act('details');act('volume')");
        waitFor("!db.settings.syncVolume&&+$('volume').value===45&&db.muted");
        js("back();back()");
    }
    private String js(String code)throws Exception{
        ArrayBlockingQueue<String> q=new ArrayBlockingQueue<>(1);
        runOnMainSync(()->view.evaluateJavascript(code,s->q.offer(s==null?"null":s)));
        String value=q.poll(6,TimeUnit.SECONDS);
        if(value==null)throw new Exception("WebView timeout");
        return value;
    }
    private void waitFor(String expr)throws Exception{
        for(int i=0;i<50;i++){if("true".equals(js("!!("+expr+")")))return;Thread.sleep(100);}
        throw new Exception("Check failed: "+expr+" · "+js("[$('toast').textContent,db.Library.length,status.id,status.pos,status.playing]"));
    }
    private void note(String s){results.append(s).append('\n');android.util.Log.i("MuProbe",s);}
    private void launch()throws Exception{
        activity=startActivitySync(new Intent(getTargetContext(),Main.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
        runOnMainSync(()->view=(WebView)((ViewGroup)((ViewGroup)activity.findViewById(android.R.id.content)).getChildAt(0)).getChildAt(0));
        waitFor("document.querySelector('nav')");
    }
    @Override public void onStart(){
        Bundle result=new Bundle();
        int code=Activity.RESULT_CANCELED;
        try{
            Context ctx=getTargetContext();
            if(!pkg.equals(ctx.getPackageName()))throw new Exception("Test package required");
            for(String x:formats){
                String name="tone."+x;
                try(InputStream in=ctx.getAssets().open(name);FileOutputStream out=new FileOutputStream(new File(ctx.getCacheDir(),name))){
                    byte[] buf=new byte[8192];int n;while((n=in.read(buf))!=-1)out.write(buf,0,n);
                }
            }
            try(FileOutputStream lyric=new FileOutputStream(new File(ctx.getCacheDir(),"tone.lrc"))){
                lyric.write("[00:00.00]Alpha\n[00:00.90]Beta\n[00:01.50]Gamma".getBytes("UTF-8"));
            }
            launch();
            note("viewport "+js("[innerWidth,innerHeight]"));
            js("db=fresh();db.muted=true;config();draw();act('settings');draft.lang='zh';draft.roots=[{uri:'content://"+pkg+".docs/tree/test',name:'test'}];draft.auto=false;act('scanNow')");
            waitFor("!scanning&&db.Library.length===6");
            note("DocumentsProvider scan "+js("db.Library.map(id=>[db.tracks[id].codec,db.tracks[id].duration])"));
            for(int i=0;i<formats.length;i++){
                js("act('track:"+i+"')");
                waitFor("status.playing&&status.id===db.Library["+i+"]&&status.pos>100&&Math.max(...status.levels)>0");
                waitFor("timed.length===3");
                js("act('details');act('lyrics');act('line:1')");
                waitFor("JSON.parse(phone.status()).pos>980&&highlight===1");
                js("act('toggle')");
                waitFor("!status.playing");
                note(formats[i]+" output clock, pre-volume FFT, synced LRC, seek, pause OK");
                js("back()");
            }
            checkVolume(ctx);
            js("act('settings');act('pane:Equalizer');$('band5').value=6;$('band5').dispatchEvent(new Event('input',{bubbles:true}));act('save')");
            waitFor("db.settings.eqEnabled&&db.settings.bands[5]===6");
            js("act('settings');act('pane:Equalizer');act('flat');act('cancel');act('heart:0');act('track:0')");
            waitFor("status.playing&&status.id===db.Library[0]");
            Field f=Player.class.getDeclaredField("session");f.setAccessible(true);
            MediaSession session=(MediaSession)f.get(Player.instance);
            MediaController controls=session.getController();
            if(!session.isActive())throw new Exception("inactive media session");
            controls.getTransportControls().skipToNext();
            waitFor("status.id===db.Library[1]&&status.playing");
            controls.getTransportControls().skipToPrevious();
            waitFor("status.id===db.Library[0]&&status.playing");
            controls.getTransportControls().pause();
            waitFor("!status.playing");
            controls.getTransportControls().play();
            waitFor("status.playing&&status.pos>150");
            if(ctx.getSystemService(NotificationManager.class).getActiveNotifications().length==0)throw new Exception("missing notification");
            note("MediaSession transport and notification OK");
            runOnMainSync(()->activity.moveTaskToBack(true));
            long pos=new JSONObject(Player.instance.status()).getLong("pos");
            Thread.sleep(450);
            JSONObject tick=new JSONObject(Player.instance.status());
            if(!tick.getBoolean("playing")||tick.getLong("pos")<=pos)throw new Exception("Background audio stopped");
            controls.getTransportControls().pause();
            Thread.sleep(200);
            runOnMainSync(()->activity.finish());
            waitForIdleSync();
            ctx.stopService(new Intent(ctx,Player.class));
            Thread.sleep(500);
            launch();
            waitFor("db.Favorites.length===1&&db.settings.lang==='zh'&&db.Library.length===6&&status.pos>0&&!status.playing");
            waitFor("db.settings.eqEnabled&&db.settings.bands[5]===6&&!db.settings.syncVolume");
            note("EQ saved and restored, background and restart with paused position, locale and favorites OK");
            code=Activity.RESULT_OK;
        }catch(Throwable e){note(android.util.Log.getStackTraceString(e));}
        finally{
            runOnMainSync(()->{if(activity!=null)activity.finish();});
            getTargetContext().stopService(new Intent(getTargetContext(),Player.class));
            result.putString("stream",results.toString());
            finish(code,result);
        }
    }
}
