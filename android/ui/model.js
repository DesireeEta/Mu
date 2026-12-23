'use strict'
const themes={
  Black:['#121216','#F8F7FA','#78D2FF'],White:['#FAFBFD','#202431','#2459D3'],
  Navy:['#0B1B33','#F1F6FF','#7BC6FF'],Forest:['#09251F','#F2FFF8','#65E2B0'],
  Plum:['#321429','#FFF2F9','#FF94BD']
}
function defaults(){
  return {lang:'en',scheme:'Black',custom:['#211F37','#F8F6FF','#BCA8FF'],blur:true,
    roots:[],auto:true,full:false,photos:null,background:true,syncVolume:false,eqEnabled:false,bands:Array(10).fill(0),follow:true,delay:3}
}
function fresh(){
  return {settings:defaults(),tracks:{},Library:[],Favorites:[],lists:[],skip:{},
    mode:'RepeatAll',volume:45,muted:false,queue:[],source:'Library'}
}
function addTo(list,ids){
  const old=list.length
  const present=new Set(list)
  for(const id of ids)if(!present.has(id)){list.push(id);present.add(id)}
  return list.length-old
}
function removeFrom(db,list,ids){
  const gone=new Set(ids)
  if(list===db.Library)for(const id of gone)db.skip[id]=1
  let n=0
  for(const id of list)if(!gone.has(id))list[n++]=id
  list.length=n
}
function merge(db,group,scan=false,full=false,manual=false){
  const seen=new Set(),added=[]
  let updated=0
  for(const t of group.tracks){
    seen.add(t.id)
    const old=db.tracks[t.id]
    if(scan&&!full&&db.skip[t.id])continue
    if(!t.title&&!old)continue
    if(old&&full)updated++
    const next=Object.assign({},old,t)
    next.manual=!scan||!!(old&&old.manual)
    next.root=scan?group.root:old&&old.root||''
    if(!old||full||!scan)next.unreadable=!!t.unreadable
    db.tracks[t.id]=next
    delete db.skip[t.id]
    added.push(t.id)
  }
  const count=addTo(db.Library,added)
  const gone=scan&&manual&&full&&group.complete?db.Library.filter(id=>{
    const t=db.tracks[id]
    return t.root===group.root&&!t.manual&&!seen.has(id)
  }):[]
  removeFrom(db,db.Library,gone)
  return {count,updated,removed:gone.length}
}
function pathOf(t){
  if(t.id.startsWith('com.android.externalstorage.documents/')){
    const path=t.id.slice(t.id.indexOf('/')+1)
    return path.startsWith('primary:')?'/storage/emulated/0/'+path.slice(8):'/storage/'+path.replace(':','/')
  }
  return t.uri
}
function importList(db,playlist){
  const normalize=s=>s.replace(/\\/g,'/').replace(/^file:\/\//i,'').toLowerCase()
  const files=new Map(),names=new Map()
  for(const t of Object.values(db.tracks)){
    files.set(normalize(pathOf(t)),t.id)
    files.set(normalize(t.uri),t.id)
    const k=normalize(t.file)
    names.set(k,names.has(k)?null:t.id)
  }
  const ids=[]
  let missing=0
  for(let row of playlist.content.split(/\r?\n/)){
    row=row.trim()
    if(!row||row.startsWith('#'))continue
    const path=normalize(row)
    const id=files.get(path)||files.get(normalize(pathOf(playlist)).replace(/[^/]+$/,'')+path)||names.get(path.split('/').pop())
    if(id)ids.push(id)
    else missing++
  }
  const name=playlist.file.replace(/\.m3u8?$/i,'')
  if(ids.length){
    let list=db.lists.find(l=>l.name===name)
    if(!list){list={name,ids:[]};db.lists.push(list)}
    addTo(list.ids,ids)
    addTo(db.Library,ids)
    for(const id of ids){db.tracks[id].manual=true;delete db.skip[id]}
  }
  return {ids,missing}
}
function parseLyrics(text){
  const lines=text.replace(/^\ufeff/,'').split(/\r\n?|\n/)
  const offset=+(text.match(/\[offset:\s*([-+]?\d+)\s*\]/i)||[0,0])[1]
  const stamp=/\[(\d{1,5}):(\d\d?)(?:[.:](\d{1,3}))?\]/g
  const range=/^((?:\d+:)?\d+:\d\d[.,]\d{1,3})\s*-->/
  const timed=new Map(),plain=[]
  function add(ms,str){
    ms=Math.max(0,Math.round(ms))
    if(!timed.has(ms))timed.set(ms,new Set())
    if(str)timed.get(ms).add(str)
  }
  for(let i=0;i<lines.length;i++){
    const line=lines[i].trim(), sub=line.match(range)
    if(!line)continue
    if(sub){
      const body=[]
      while(lines[i+1]&&lines[i+1].trim()&&!range.test(lines[i+1]))body.push(lines[++i].trim())
      const words=body.join('\n').replace(/<[^>]+>/g,'').replace(/&amp;/g,'&').replace(/&lt;/g,'<').replace(/&gt;/g,'>')
      if(words)add(sub[1].replace(',','.').split(':').reduce((x,y)=>x*60+(+y),0)*1000,words)
    }else{
      const words=line.replace(stamp,'').replace(/<\d+:\d\d(?:\.\d+)?>/g,'').trim()
      if(!words)continue
      if(words===line&&!/^\[[a-z]+:.*\]$/i.test(line))plain.push({ms:-1,text:line})
      let m
      while((m=stamp.exec(line)))add((m[1]*60+(+m[2]))*1000+Number('0.'+(m[3]||'0'))*1000-offset,words)
    }
  }
  return timed.size?Array.from(timed,([ms,words])=>({ms,text:[...words].join('\n')})).sort((a,b)=>a.ms-b.ms):plain
}
function activeCue(lines,ms){
  if(!lines.length||lines[0].ms<0)return -1
  let l=0,r=lines.length
  while(l<r){let mid=(l+r)>>1;if(lines[mid].ms<=ms)l=mid+1;else r=mid}
  return l-1
}
function rgb(hex){return hex.slice(1).match(/../g).map(c=>parseInt(c,16))}
function hex(rgb){return '#'+rgb.map(c=>Math.round(c).toString(16).padStart(2,'0')).join('').toUpperCase()}
function contrast(s){
  const [bg,fg,accent]=themes[s.scheme]||s.custom
  function lum(c){return rgb(c).reduce((n,x,i)=>n+[.2126,.7152,.0722][i]*(x<11?x/3294.6:((x/255+.055)/1.055)**2.4),0)+.05}
  const on=c=>lum(c)>.23?'#000000':'#FFFFFF'
  const blend=(x,y,f)=>hex(rgb(x).map((c,i)=>c+(rgb(y)[i]-c)*f))
  function legible(c,min){
    for(let i=0;i<=40;i++){
      const ink=blend(c,on(bg),i/40),k=lum(ink)/lum(bg)
      if(Math.max(k,1/k)>=min)return ink
    }
    return on(bg)
  }
  const ink=legible(fg,5.4),a=legible(accent,4.5)
  return {bg,ink,a,on:on(a),muted:legible(blend(bg,ink,.68),4.5),panel:blend(bg,ink,.08),edge:blend(bg,ink,.16),tint:blend(bg,a,.15)}
}
if(typeof module!=='undefined')module.exports={fresh,merge,removeFrom,importList,pathOf,addTo,parseLyrics,activeCue,contrast}
