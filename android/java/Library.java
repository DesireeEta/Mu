package io.github.desireeeta.mu;

import android.content.*;
import android.database.Cursor;
import android.graphics.*;
import android.net.Uri;
import android.os.storage.*;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;
import java.io.*;
import java.nio.charset.*;
import java.util.*;
import org.json.*;

final class Library {
    private final Context app;
    private final ContentResolver cr;
    Library(Context context){app=context;cr=app.getContentResolver();}
    private static final String[] COL={Document.COLUMN_DOCUMENT_ID,Document.COLUMN_DISPLAY_NAME,
        Document.COLUMN_MIME_TYPE,Document.COLUMN_SIZE,Document.COLUMN_LAST_MODIFIED};
    static final String LOCAL="com.android.externalstorage.documents";
    static String key(Uri u){
        try{return u.getAuthority()+"/"+DocumentsContract.getDocumentId(u);}
        catch(Exception e){return u.toString();}
    }
    static String name(Uri tree){
        try{return DocumentsContract.getTreeDocumentId(tree);}catch(Exception e){return tree.toString();}
    }
    static String text(InputStream stream) throws Exception{
        try(InputStream in=stream;ByteArrayOutputStream data=new ByteArrayOutputStream()){
            byte[] buf=new byte[8192];
            int n;
            while((n=in.read(buf))!=-1){
                if(data.size()+n>4000000)throw new IOException();
                data.write(buf,0,n);
            }
            byte[] raw=data.toByteArray();
            if(raw.length>=2 && ((raw[0]==-1&&raw[1]==-2)||(raw[0]==-2&&raw[1]==-1)))return new String(raw,"UTF-16");
            try{return StandardCharsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(raw)).toString();}
            catch(CharacterCodingException e){return new String(raw,"GB18030");}
        }
    }
    String read(String uri)throws Exception{return text(cr.openInputStream(Uri.parse(uri)));}
    private static String stem(String file){int p=file.lastIndexOf('.');return p<0?file:file.substring(0,p);}
    private static String ext(String file){return file.substring(file.lastIndexOf('.')+1).toLowerCase(Locale.ROOT);}
    private static boolean music(String file){return ext(file).matches("mp3|flac|wav|m4a|wma|aif|aiff|aac|ogg|opus");}
    private static boolean image(String file){return ext(file).matches("png|jpe?g|bmp|gif|webp|tiff?");}
    private JSONObject entry(Uri u,Cursor row,String dir,String root)throws Exception{
        String filename=row.getString(1);
        if(filename==null)filename=u.getLastPathSegment();
        if(dir.isEmpty()&&LOCAL.equals(u.getAuthority())){
            String id=DocumentsContract.getDocumentId(u);
            if(id.contains("/"))dir=id.substring(0,id.lastIndexOf('/'));
        }
        return new JSONObject().put("id",key(u)).put("uri",u.toString()).put("file",filename).put("dir",dir)
            .put("root",root).put("size",row.getLong(3)).put("mtime",row.getLong(4));
    }
    private void probe(JSONObject t)throws Exception{
        String filename=t.getString("file");
        t.put("title",stem(filename));
        try(Audio a=new Audio(cr,t.getString("uri"),false)){
            JSONObject m=a.metadata(),tags=m.getJSONObject("tags");
            for(String k:new String[]{"duration","kbps","rate","codec","images"})t.put(k,m.get(k));
            for(String k:new String[]{"artist","album","title"}){
                String value=tags.optString(k).trim();
                if(!value.isEmpty())t.put(k,value.substring(0,Math.min(1024,value.length())));
            }
        }catch(Exception e){t.put("unreadable",true);}
    }
    JSONObject details(String uri)throws Exception{
        try(Audio a=new Audio(cr,uri,false)){return a.metadata();}
    }
    JSONObject files(JSONArray uris)throws Exception{
        JSONArray tracks=new JSONArray(),lists=new JSONArray();
        int errors=0;
        for(int i=0;i<uris.length();i++){
            Uri u=Uri.parse(uris.getString(i));
            try(Cursor c=cr.query(u,COL,null,null,null)){
                if(c==null||!c.moveToFirst())throw new IOException();
                JSONObject t=entry(u,c,"","");
                if(ext(t.getString("file")).matches("m3u8?")){
                    lists.put(t.put("content",read(u.toString())));
                }else if(music(t.getString("file"))){probe(t);tracks.put(t);}
                else errors++;
            }catch(Exception e){errors++;}
        }
        return new JSONObject().put("tracks",tracks).put("lists",lists).put("errors",errors);
    }
    JSONObject tree(String root,boolean pictures,JSONObject known)throws Exception{
        Uri tree=Uri.parse(root);
        JSONArray tracks=new JSONArray(),photos=new JSONArray();
        HashSet<String> seen=new HashSet<>();
        ArrayDeque<String[]> todo=new ArrayDeque<>();
        todo.add(new String[]{name(tree),name(tree)});
        boolean complete=true;
        while(!todo.isEmpty()){
            if(Thread.interrupted())throw new InterruptedException();
            String[] item=todo.remove();
            if(!seen.add(item[0]))continue;
            Uri children=DocumentsContract.buildChildDocumentsUriUsingTree(tree,item[0]);
            Map<String,String> nearby=new HashMap<>();
            ArrayList<JSONObject> audio=new ArrayList<>();
            try(Cursor c=cr.query(children,COL,null,null,null)){
                if(c==null)throw new IOException();
                if(c.getExtras().getBoolean(DocumentsContract.EXTRA_LOADING)||c.getExtras().containsKey(DocumentsContract.EXTRA_ERROR))
                    complete=false;
                while(c.moveToNext()){
                    String id=c.getString(0),file=c.getString(1);
                    if(file==null||id==null){complete=false;continue;}
                    if(Document.MIME_TYPE_DIR.equals(c.getString(2))){
                        todo.add(new String[]{id,item[1]+"/"+file});continue;
                    }
                    Uri u=DocumentsContract.buildDocumentUriUsingTree(tree,id);
                    if(pictures){if(image(file))photos.put(u.toString());}
                    else if(music(file))audio.add(entry(u,c,item[1],root));
                    else nearby.put(file.toLowerCase(Locale.ROOT),u.toString());
                }
            }catch(Exception e){complete=false;continue;}
            for(JSONObject t:audio){
                if(Thread.interrupted())throw new InterruptedException();
                String base=stem(t.getString("file")).toLowerCase(Locale.ROOT);
                for(String x:new String[]{"lrc","srt","vtt","txt"}){
                    String match=nearby.get(base+"."+x);
                    if(match!=null){t.put("side",match);break;}
                }
                outer:for(String b:new String[]{base,"cover","folder","front","封面"})
                    for(String x:new String[]{"jpg","jpeg","png","webp","bmp","gif"}){
                        String match=nearby.get(b+"."+x);
                        if(match!=null){t.put("cover",match);break outer;}
                    }
                if(!known.has(t.getString("id")))probe(t);
                tracks.put(t);
            }
        }
        return new JSONObject().put("root",root).put("complete",complete).put("tracks",tracks).put("photos",photos);
    }
    // A failed query or a revoked permission is not evidence of deletion.
    boolean missing(Uri u){
        try{
            if(!LOCAL.equals(u.getAuthority()))return false;
            String volume=DocumentsContract.getDocumentId(u).split(":",2)[0];
            boolean online=false,allowed=false;
            for(StorageVolume v:app.getSystemService(StorageManager.class).getStorageVolumes()){
                if((v.isPrimary()&&volume.equals("primary")||volume.equalsIgnoreCase(v.getUuid()))&&
                    ("mounted".equals(v.getState())||"mounted_ro".equals(v.getState())))online=true;
            }
            if(!online)return false;
            for(UriPermission grant:cr.getPersistedUriPermissions()){
                Uri p=grant.getUri();
                if(grant.isReadPermission() && (p.equals(u)||(DocumentsContract.isTreeUri(u) &&
                    DocumentsContract.isTreeUri(p) && p.getAuthority().equals(u.getAuthority())&&name(p).equals(name(u)))))
                    allowed=true;
            }
            if(!allowed)return false;
            try(Cursor c=cr.query(u,new String[]{Document.COLUMN_DOCUMENT_ID},null,null,null)){
                return c!=null&&!c.moveToFirst()&&!c.getExtras().getBoolean(DocumentsContract.EXTRA_LOADING)
                    &&!c.getExtras().containsKey(DocumentsContract.EXTRA_ERROR);
            }
        }catch(Exception ignored){return false;}
    }
    byte[] art(String uri,boolean embedded)throws Exception{
        byte[] data;
        if(embedded){
            try(Audio a=new Audio(cr,uri,false)){data=a.cover();}
            if(data==null)return null;
        }else try(InputStream in=cr.openInputStream(Uri.parse(uri));ByteArrayOutputStream out=new ByteArrayOutputStream()){
            byte[] buf=new byte[8192];
            int n;
            while((n=in.read(buf))!=-1){
                if(out.size()+n>16000000)return null;
                out.write(buf,0,n);
            }
            data=out.toByteArray();
        }
        BitmapFactory.Options opt=new BitmapFactory.Options();
        opt.inJustDecodeBounds=true;
        BitmapFactory.decodeByteArray(data,0,data.length,opt);
        opt.inJustDecodeBounds=false;
        opt.inSampleSize=1;
        while(Math.max(opt.outWidth,opt.outHeight)/opt.inSampleSize>1200)opt.inSampleSize*=2;
        Bitmap image=BitmapFactory.decodeByteArray(data,0,data.length,opt);
        if(image==null)return null;
        ByteArrayOutputStream out=new ByteArrayOutputStream();
        image.compress(Bitmap.CompressFormat.JPEG,88,out);
        image.recycle();
        return out.toByteArray();
    }
}
