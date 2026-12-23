package io.github.desireeeta.mu;

import android.app.Activity;
import android.content.*;
import android.database.ContentObserver;
import android.graphics.Color;
import android.net.Uri;
import android.media.AudioManager;
import android.os.*;
import android.provider.DocumentsContract;
import android.util.*;
import android.view.*;
import android.webkit.*;
import java.io.*;
import java.util.*;
import java.util.concurrent.*;
import org.json.*;

public final class Main extends Activity {
    static volatile boolean visible;
    private WebView web;
    private Library library;
    private final ExecutorService io=Executors.newSingleThreadExecutor();
    private final ExecutorService disk=Executors.newSingleThreadExecutor();
    private final Handler main=new Handler(Looper.getMainLooper());
    private AtomicFile file;
    private String picking="", extra="";
    private volatile boolean ready;
    private final LruCache<String,byte[]> covers=new LruCache<String,byte[]>(12*1024*1024){
        protected int sizeOf(String key,byte[] value){return value.length;}
    };
    private final Runnable changed=()->send("check",new JSONObject());
    private final ContentObserver watcher=new ContentObserver(main){
        @Override public void onChange(boolean self){
            main.removeCallbacks(changed);main.postDelayed(changed,1500);
        }
    };
    private void watch(JSONArray roots){
        ContentResolver cr=getContentResolver();
        cr.unregisterContentObserver(watcher);
        for(int i=0;i<roots.length();i++){
            try{
                Uri root=Uri.parse(roots.getString(i));
                cr.registerContentObserver(root,true,watcher);
                cr.registerContentObserver(Uri.parse("content://"+root.getAuthority()+"/document"),true,watcher);
            }catch(Exception ignored){}
        }
    }
    @Override public void onCreate(Bundle state){
        super.onCreate(state);
        if(state!=null){picking=state.getString("pick","");extra=state.getString("extra","");}
        file=new AtomicFile(new File(getFilesDir(),"library.json"));
        library=new Library(getApplicationContext());
        web=new WebView(this);
        web.setBackgroundColor(Color.rgb(18,18,22));
        WebSettings s=web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setBlockNetworkLoads(true);
        s.setTextZoom(100);
        web.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest r){return true;}
            @Override public WebResourceResponse shouldInterceptRequest(WebView v,WebResourceRequest r){
                Uri u=r.getUrl();
                try{
                    if(!"mu.local".equals(u.getHost())||!"https".equals(u.getScheme()))throw new IOException();
                    String name=u.getLastPathSegment();
                    if("art".equals(name)){
                        String key=u.toString();
                        byte[] data=covers.get(key);
                        if(data==null){
                            data=library.art(u.getQueryParameter("u"),"1".equals(u.getQueryParameter("embedded")));
                            if(data==null)throw new IOException();
                            covers.put(key,data);
                        }
                        return new WebResourceResponse("image/jpeg",null,new ByteArrayInputStream(data));
                    }
                    if(!name.matches("[a-zA-Z0-9_-]+\\.(html|css|js|png|txt|json)"))throw new IOException();
                    String mime=name.endsWith(".js")?"application/javascript":name.endsWith(".css")?"text/css":
                        name.endsWith(".png")?"image/png":name.endsWith(".json")?"application/json":
                        name.endsWith(".txt")?"text/plain":"text/html";
                    return new WebResourceResponse(mime,"UTF-8",getAssets().open(name));
                }catch(Exception e){return new WebResourceResponse("text/plain","UTF-8",404,"Unavailable",null,new ByteArrayInputStream(new byte[0]));}
            }
        });
        web.addJavascriptInterface(new Bridge(),"phone");
        android.widget.FrameLayout box=new android.widget.FrameLayout(this);
        box.setBackgroundColor(Color.rgb(18,18,22));
        box.addView(web);
        box.setOnApplyWindowInsetsListener((v,in)->{
            v.setPadding(in.getSystemWindowInsetLeft(),in.getSystemWindowInsetTop(),in.getSystemWindowInsetRight(),in.getSystemWindowInsetBottom());
            return in.consumeSystemWindowInsets();
        });
        setContentView(box);
        web.loadUrl("https://mu.local/index.html");
    }
    @Override protected void onSaveInstanceState(Bundle b){
        b.putString("pick",picking);b.putString("extra",extra);super.onSaveInstanceState(b);
    }
    @Override protected void onStart(){
        super.onStart();visible=true;
        if(Player.instance==null)startService(new Intent(this,Player.class));
        if(ready)send("resume",new JSONObject());
    }
    @Override protected void onStop(){
        visible=false;
        if(picking.isEmpty()&&Player.instance!=null)Player.instance.command("hidden",new JSONObject());
        super.onStop();
    }
    @Override public void onBackPressed(){
        if(ready)web.evaluateJavascript("back()",null);else super.onBackPressed();
    }
    @Override public void onDestroy(){
        if(Player.instance!=null)Player.instance.endPreview();
        getContentResolver().unregisterContentObserver(watcher);
        main.removeCallbacksAndMessages(null);
        disk.shutdown();io.shutdownNow();
        web.removeJavascriptInterface("phone"); web.destroy();
        super.onDestroy();
    }
    private void send(String op,Object result){
        String payload=result.toString();
        main.post(()->{
            if(!isDestroyed())web.evaluateJavascript("receive("+JSONObject.quote(op)+",JSON.parse("+JSONObject.quote(payload)+"))",null);
        });
    }
    private void pick(String kind,String value){
        boolean export="export".equals(kind);
        boolean tree=kind.equals("folder")||kind.equals("root")||kind.equals("pictures");
        Intent i=new Intent(export?Intent.ACTION_CREATE_DOCUMENT:tree?Intent.ACTION_OPEN_DOCUMENT_TREE:Intent.ACTION_OPEN_DOCUMENT);
        if(!tree)i.addCategory(Intent.CATEGORY_OPENABLE).setType(export?"audio/x-mpegurl":"*/*");
        if(export)i.putExtra(Intent.EXTRA_TITLE,"Mu.m3u8");
        if("music".equals(kind))i.putExtra(Intent.EXTRA_ALLOW_MULTIPLE,true);
        i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION|Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION);
        picking=kind;extra=value;
        try{startActivityForResult(i,42);}catch(Exception e){picking="";send("ReadError",new JSONObject());}
    }
    @Override protected void onActivityResult(int request,int result,Intent intent){
        super.onActivityResult(request,result,intent);
        final String kind=picking, target=extra;picking="";extra="";
        if(request!=42||result!=RESULT_OK||intent==null)return;
        ArrayList<Uri> picks=new ArrayList<>();
        ClipData clip=intent.getClipData();
        if(clip!=null)for(int i=0;i<clip.getItemCount();i++)picks.add(clip.getItemAt(i).getUri());
        else if(intent.getData()!=null)picks.add(intent.getData());
        if(picks.isEmpty())return;
        io.execute(()->{
            try{
                Uri u=picks.get(0);
                if(kind.equals("export")){
                    try(OutputStream out=getContentResolver().openOutputStream(u,"wt")){out.write(target.getBytes("UTF-8"));}
                    send("Exported",new JSONObject());return;
                }
                JSONArray uris=new JSONArray();
                for(Uri doc:picks){
                    if(doc==null||!"content".equals(doc.getScheme()))continue;
                    try{getContentResolver().takePersistableUriPermission(doc,Intent.FLAG_GRANT_READ_URI_PERMISSION);}
                    catch(SecurityException ignored){send("ReadError",new JSONObject());}
                    uris.put(doc.toString());
                }
                JSONObject info=new JSONObject().put("uri",u.toString()).put("name",Library.name(u)).put("target",target);
                if(kind.equals("music")){send("Loading",info);send("music",library.files(uris));}
                else if(kind.equals("folder")){send("Scanning",info);send("folder",library.tree(u.toString(),false,new JSONObject()));}
                else send(kind,info);
            }catch(Exception e){send("export".equals(kind)?"ExportError":"ReadError",new JSONObject());}
        });
    }
    private void task(String op,JSONObject data){
        try{
            String uri=data.optString("uri");
            switch(op){
                case "artFolder":send(op,library.tree(uri,true,new JSONObject()));break;
                case "info":send(op,library.details(uri).put("id",data.getString("id")));break;
                case "lines":
                    String lyrics="";
                    for(String field:new String[]{"preferred","side"}){
                        if(!data.optString(field).isEmpty())try{
                            lyrics=library.read(data.getString(field));
                            if(!lyrics.trim().isEmpty())break;
                        }catch(Exception ignored){}
                    }
                    if(lyrics.trim().isEmpty())lyrics=library.details(uri).optString("lyrics");
                    send(op,new JSONObject().put("id",data.getString("id")).put("text",lyrics));break;
                case "scan":
                    JSONArray results=new JSONArray(),roots=data.getJSONArray("roots");
                    JSONObject known=data.getJSONObject("known");
                    for(int i=0;i<roots.length();i++)
                        results.put(library.tree(roots.getString(i),false,known));
                    send(op,new JSONObject().put("results",results).put("full",data.getBoolean("full")).put("manual",data.getBoolean("manual")));
                    break;
                case "missing":
                    JSONArray items=data.getJSONArray("items"),missing=new JSONArray();
                    for(int i=0;i<items.length();i++){
                        JSONObject t=items.getJSONObject(i);
                        if(library.missing(Uri.parse(t.getString("uri"))))missing.put(t.getString("id"));
                    }
                    send(op,new JSONObject().put("removed",missing).put("total",items.length()));break;
            }
        }catch(Exception e){send(op.equals("scan")?"ScanError":op.equals("lines")?"LyricsError":"ReadError",new JSONObject());}
    }
    private final class Bridge {
        @JavascriptInterface public String load(){
            ready=true;
            try{return new String(file.readFully(),"UTF-8");}catch(Exception ignored){return "{}";}
        }
        @JavascriptInterface public void save(String json){
            disk.execute(()->{
                FileOutputStream out=null;
                try{
                    out=file.startWrite();out.write(json.getBytes("UTF-8"));file.finishWrite(out);
                }catch(Exception e){if(out!=null)file.failWrite(out);send("SaveError",new JSONObject());}
            });
        }
        @JavascriptInterface public String mediaVolume(){
            Player p=Player.instance;
            return p==null?"{}":p.mediaVolume();
        }
        @JavascriptInterface public String status(){
            Player p=Player.instance;
            return p==null?"{}":p.status();
        }
        @JavascriptInterface public void post(String op,String json){
            try{
                JSONObject data=new JSONObject(json);
                switch(op){
                    case "scan":case "missing":case "lines":case "info":case "artFolder":
                        io.execute(()->task(op,data));return;
                }
                main.post(()->{
                    switch(op){
                        case "pick":pick(data.optString("kind"),data.optString("target"));break;
                        case "watch":watch(data.optJSONArray("roots"));break;
                        case "copy":getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("μ",data.optString("text")));send("Copied",data);break;
                        case "minimize":moveTaskToBack(true);break;
                        case "exit":stopService(new Intent(Main.this,Player.class));finishAndRemoveTask();break;
                        default:
                            Player p=Player.instance;
                            if("settings".equals(op)){
                                int stream=data.optBoolean("syncVolume")?
                                    AudioManager.STREAM_MUSIC:AudioManager.USE_DEFAULT_STREAM_TYPE;
                                if(getVolumeControlStream()!=stream)setVolumeControlStream(stream);
                            }
                            if(p!=null)p.command(op,data);
                            else send("Interrupted",new JSONObject());
                    }
                });
            }catch(Exception e){send("ReadError",new JSONObject());}
        }
    }
}
