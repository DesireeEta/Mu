
'use strict'
const $=id=>document.getElementById(id)
const langs={en:'English',zh:'简体中文',fr:'Français',ja:'日本語',de:'Deutsch'}
const paths={
 back:'M15 5l-7 7 7 7',right:'M9 5l7 7-7 7',down:'M5 9l7 7 7-7',close:'M6 6l12 12M18 6L6 18',
 plus:'M12 5v14M5 12h14',more:'M5 12h.02M12 12h.02M19 12h.02',folder:'M3 6q0-2 2-2h5l2 3h7q2 0 2 2v9q0 2-2 2H5q-2 0-2-2z',
 search:'M17 10a7 7 0 1 1-14 0 7 7 0 0 1 14 0m-2 5 6 6',
 settings:'M3 6h4m4 0h10M3 12h10m4 0h4M3 18h4m4 0h10M11 6a2 2 0 1 1-4 0 2 2 0 1 1 4 0M17 12a2 2 0 1 1-4 0 2 2 0 1 1 4 0M11 18a2 2 0 1 1-4 0 2 2 0 1 1 4 0',
 heart:'M12 21 3.8 13C-2 6 7 0 12 6.5 17 0 26 6 20.2 13Z',
 note:'M9 17V5l11-2v12M9 17a3.5 3 0 1 1-7 0 3.5 3 0 1 1 7 0m11-2a3.5 3 0 1 1-7 0 3.5 3 0 1 1 7 0M9 9l11-2',
 play:'M7 4l13 8-13 8Z',pause:'M6 5h3v14H6zM15 5h3v14h-3z',
 next:'M5 5l10 7-10 7zM18 5v14',prev:'M19 5 9 12l10 7zM6 5v14',
 check:'M4 12l5 5 11-11',box:'M4 4h16v16H4Z',
 list:'M9 6h12M9 12h12M9 18h12M3 6h1M3 12h1M3 18h1',
 manage:'M10 7h11M10 17h11M2 6l2 2 3-4M2 16l2 2 3-4',
 info:'M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0M12 11v6m0-10v.3',
 lyrics:'M3 4h18v13H9l-5 4V4M8 9h8M8 13h5',
 sound:'M3 9h4l5-4v14l-5-4H3ZM16 9q3 3 0 6M19 6q6 6 0 12',
 mute:'M3 9h4l5-4v14l-5-4H3ZM16 10l5 5m0-5-5 5',
 RepeatAll:'M3 10q0-5 5-5h12l-3-3m3 3-3 3M21 14q0 5-5 5H4l3 3m-3-3 3-3',
 Shuffle:'M3 6h2q3 0 7 6t7 6h2l-3-3m3 3-3 3M3 18q4 0 6-3m6-6q2-3 6-3l-3-3m3 3-3 3',
 Sequential:'M3 6h18M3 12h18M3 18h18l-3-3m3 3-3 3',
 RepeatOne:'M3 10q0-5 5-5h12l-3-3m3 3-3 3M21 14q0 5-5 5H4l3 3m-3-3 3-3M10 10l2-1v6',
 export:'M12 15V3m-5 5 5-5 5 5M4 14v6h16v-6',exit:'M9 4H4v16h5M9 12h12l-4-4m4 4-4 4',
 trash:'M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7',
 palette:'M12 3a9 9 0 1 0 0 18c5 0-2-7 4-7s7-10-4-11ZM7 10h.3M11 7h.3M16 9h.3',
 globe:'M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0M2 12h20M12 2q-8 10 0 20 8-10 0-20',
 locate:'M20 12a8 8 0 1 1-16 0 8 8 0 1 1 16 0M12 1v5m0 12v5M1 12h5m12 0h5M12 12h.1'
}
const esc=s=>String(s==null?'':s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))
function icon(k,fill=false){
  return '<svg aria-hidden="true" viewBox="0 0 24 24"><path '+(fill||['play','next','prev','pause'].includes(k)?'fill="currentColor" ':'')+(k==='more'?'stroke-width="3.8" ':'')+'d="'+paths[k]+'"/></svg>'
}
let db=fresh(),draft=null,page='library',pane='',tab='Library',folder=null,byFolder=false,custom=-1
let query='',manage=false,selected=new Set(),shown=[],groups=[],scrollTop=0,actions=[],modal=null
let words={},guide={},status={playing:false,id:'',pos:0},timed=[],highlight=-1,preview=false,followTimer,toastTimer
let pendingLists=[]
let pictures=[],randomArt={},scanning=false,drag=null,detailLyrics=false,editing=0,scanReport='',lastScan=0
const post=(op,data={})=>phone.post(op,JSON.stringify(data))
const pick=(kind,target='')=>post('pick',{kind,target})
const prefs=()=>draft||db.settings
const tr=(key,...args)=>String((words[prefs().lang]||{})[key]||key).replace(/\{(\d)(?::[^}]*)?\}/g,(_,i)=>args[i]??'')
const time=ms=>Math.floor(ms/60000)+':'+String(Math.floor(ms/1000)%60).padStart(2,'0')
const now=()=>db.tracks[status.id]
const base=()=>tab==='Playlists'?db.lists[custom]?.ids:db[tab]
const roots=()=>db.settings.roots.map(r=>r.uri)
const folderMode=()=>tab==='Library'&&byFolder
const source=()=>tab==='Playlists'?'list:'+db.lists[custom]?.name:tab
const simple=()=>!query&&!folderMode()&&tab!=='Playlists'
const jsonCopy=x=>JSON.parse(JSON.stringify(x))
function save(){phone.save(JSON.stringify(db))}
function config(commitEq=false){
  post('settings',{mode:db.mode,volume:db.muted?0:db.volume/100,background:db.settings.background,
    syncVolume:db.settings.syncVolume,eq:commitEq?curve(db.settings):undefined})
}
function theme(){
  const colors=contrast(prefs())
  for(const k in colors)document.documentElement.style.setProperty('--'+k,colors[k])
  document.documentElement.lang=prefs().lang
  document.documentElement.style.colorScheme=colors.ink==='#000000'||rgb(colors.bg)[1]>145?'light':'dark'
}
function toast(message){
  $('toast').textContent=message;$('toast').hidden=false
  clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,3000)
}
function btn(op,text,cls='',title=''){
  return '<button class="'+cls+'" data-op="'+esc(op)+'" '+(title?'aria-label="'+esc(title)+'"':'')+'>'+text+'</button>'
}
const ib=(op,img,key,cls='',fill=false)=>btn(op,icon(img,fill),'i '+cls,tr(key))
const label=(op,key,img='',cls='')=>btn(op,(img?icon(img):'')+esc(tr(key)),cls)
function menu(op,img,title,tip=''){
  return btn(op,icon(img)+'<span class="grow">'+esc(title)+(tip?'<small>'+esc(tip)+'</small>':'')+'</span>'+icon('right'),'menu')
}
function head(title,extra=''){
  return '<header>'+ib('back','back','Back')+'<h1 class="grow ell">'+esc(title)+'</h1>'+extra+'</header>'
}
function sheet(title,body){
  $('overlay').classList.remove('volumePopup')
  $('sheet').innerHTML='<header><h2 class="grow">'+esc(title)+'</h2>'+ib('close','close','Close')+'</header>'+body
  $('sheet').scrollTop=0;$('overlay').hidden=false
}
function closeSheet(){
  $('overlay').hidden=true
  if($('overlay').classList.contains('volumePopup')){
    $('overlay').classList.remove('volumePopup');$('sheet').replaceChildren()
  }
  modal=null
}
function choices(title,items){
  actions=items.filter(Boolean)
  sheet(title,actions.map(([img,title],i)=>menu('action:'+i,img,title)).join(''))
}
function confirmSheet(title,message,fn){
  modal=fn
  sheet(title,'<p>'+esc(message)+'</p><div class="row">'+label('close','Cancel','','grow soft')+label('confirm','OK','','grow primary')+'</div>')
}
function url(t){
  if(!t)return ''
  const embedded=+t.images>0
  let u=embedded?t.uri:t.cover
  if(!embedded&&pictures.length){
    if(!randomArt[t.id])randomArt[t.id]=pictures[Math.floor(Math.random()*pictures.length)]
    u=randomArt[t.id]
  }
  return u?'art?embedded='+(embedded?1:0)+'&u='+encodeURIComponent(u)+'&v='+(t.mtime||0):''
}
function art(t,big=false){
  const u=url(t)
  return '<span class="art '+(big?'big':'')+'"><span class="record"></span>'+(u?'<img alt="" loading="lazy" src="'+esc(u)+'">':'')+'</span>'
}
function description(t){
  return '<span class="grow"><span class="ell name">'+esc(t.title)+'</span><span class="ell sub">'+esc(t.artist||tr('UnknownArtist'))+esc(t.album?'  ·  '+t.album:'')+'</span></span>'
}
function heart(id,op){
  let liked=db.Favorites.includes(id)
  return ib(op,'heart',liked?'Unlike':'Favorite',liked?'accent':'',liked)
}
function playBtn(){return ib('toggle',status.playing?'pause':'play',status.playing?'Pause':'Play','play primary')}
function dock(){
  const t=now()
  return t?'<div class="dock"><div class="progress" id="bar"></div><div class="mini">'+
    btn('details',art(t)+description(t),'item')+ib('prev','prev','Previous')+playBtn()+ib('next','next','Next')+'</div></div>':''
}
function clearView(){
  query='';manage=false;selected.clear();scrollTop=0
  if($('list'))$('list').scrollTop=0
}
function draw(){
  let search=$('search'),focus=search&&document.activeElement===search
  let caret=focus?search.selectionStart:0
  if($('list'))scrollTop=$('list').scrollTop
  const y=$('prefs')?.scrollTop||0
  theme()
  if(page==='settings'){
    $('app').innerHTML=settings()
    $('prefs').scrollTop=y
    return
  }
  if(page==='player'&&now()){player();return}
  page='library'
  const title=tab==='Playlists'&&custom>=0?db.lists[custom].name:tr(tab)
  const nested=custom>=0||folder!==null
  $('app').innerHTML='<header>'+(nested?ib('up','back','GoUp'):'<img class="brand" src="icon.png" alt="μ">')+
    '<h1 class="grow ell">'+esc(folder?.split('/').pop()||title)+'</h1>'+ib('add','plus','AddMusic','active')+ib('settings','settings','Settings')+ib('options','more','Options')+'</header>'+
    '<nav>'+['Library','Favorites','Playlists'].map(k=>label('tab:'+k,k,'',tab===k?'active':'')).join('')+'</nav>'+
    '<div class="row search">'+icon('search')+'<input id="search" type="text" enterkeyhint="search" placeholder="'+esc(tr('Search'))+'" value="'+esc(query)+'">'+ib('clear','close','ClearSearch')+'</div>'+
    '<div class="row tools" id="tools"></div><div id="list"></div>'+dock()
  rows()
  $('list').scrollTop=scrollTop
  if(focus){$('search').focus();$('search').setSelectionRange(caret,caret)}
  progress()
}
function matches(t){
  return [t.file,t.title,t.artist,t.album].join(' ').toLowerCase().includes(query.trim().toLowerCase())
}
function rows(){
  const ids=base()||[]
  const folders=folderMode(),inGroups=(folders&&folder===null)||(tab==='Playlists'&&custom<0)
  let result=''
  document.querySelector('[data-op="clear"]').style.visibility=query?'visible':'hidden'
  if(inGroups){
    groups=[]
    if(folders){
      const map=new Map(),enabled=new Set(roots())
      for(const id of ids){
        const t=db.tracks[id]
        if(!enabled.has(t.root))continue
        if(!map.has(t.dir))map.set(t.dir,[])
        map.get(t.dir).push(id)
      }
      groups=Array.from(map,([name,ids])=>({name,ids})).sort((a,b)=>a.name.localeCompare(b.name))
    }else groups=db.lists.map((l,index)=>({...l,index}))
    groups=groups.filter(g=>g.name.toLowerCase().includes(query.trim().toLowerCase())||g.ids.some(id=>matches(db.tracks[id])))
    shown=groups.flatMap(g=>g.ids)
    result=groups.map((g,i)=>'<div class="tile">'+btn('group:'+i,'<span class="art">'+icon(folders?'folder':'list')+'</span><span class="grow"><span class="ell name">'+esc(g.name.split('/').pop())+'</span><span class="ell sub">'+esc(tr('TrackCount',g.ids.length)+(folders?' · '+g.name:''))+'</span></span>','item')+ib('groupPlay:'+i,'play','PlayAll')+(!folders?ib('delete:'+i,'trash','DeleteList'):'')+'</div>').join('')
  }else{
    shown=ids.filter(id=>{const t=db.tracks[id];return (!folders||t.dir===folder&&roots().includes(t.root))&&matches(t)})
    const liked=new Set(db.Favorites)
    result=shown.map((id,i)=>{
      const t=db.tracks[id],on=selected.has(id),current=status.id===id
      return '<div data-row="'+i+'" class="track'+(current?' current':'')+(on?' selected':'')+'">'+
        btn('track:'+i,(manage?icon(on?'check':'box'):art(t))+description(t),'item')+
        (manage?'':ib('heart:'+i,'heart',liked.has(id)?'Unlike':'Favorite',liked.has(id)?'accent':'',liked.has(id))+ib('menu:'+i,'more','Options'))+'</div>'
    }).join('')
  }
  let tools=''
  if(manage){
    tools=ib('select','manage','SelectAll')+'<span class="grow ell">'+esc(tr('Selected',selected.size))+'</span>'+ib('bulk','more','Manage')+label('manage','Done','','accent')
  }else{
    if(tab==='Library')tools+=label('folders',folders?'AllTracks':'ByFolder',folders?'list':'folder','accent')
    if(tab==='Playlists'&&custom<0)tools+=label('new','NewList','','accent')
    tools+='<span class="grow ell center sub">'+esc(shown.length?tr('TrackCount',shown.length):'')+'</span>'
    if(shown.length)tools+=ib('playAll','play','PlayAll','accent')+(!inGroups?ib('manage','manage','Manage'):'')
  }
  $('tools').innerHTML=tools
  if(!result){
    const first=!query&&!folders&&tab==='Library'
    const msg=query?'NoTracks':folders?'ScanHelp':tab==='Favorites'?'LikeHelp':tab==='Playlists'?(custom<0?'NewHelp':'PlaylistEmpty'):'Welcome'
    result='<div class="empty"><div class="hero"><div class="record"></div>'+icon(tab==='Favorites'?'heart':'note')+'</div><h2>'+esc(tr(msg))+'</h2>'+
      (first?label('music','AddMusic','plus','primary')+label('folder','AddFolder','folder','soft'):
      folders?label('scanSettings','Scan','folder','soft'):tab==='Playlists'&&custom<0?label('new','NewList','','primary'):'')+'</div>'
  }
  $('list').innerHTML=result
}


function sendQueue(op,ids,index){
  post(op,{items:ids.map(id=>{
    const {uri,title,artist,duration}=db.tracks[id]
    return {id,uri,title,artist,duration}
  }),index})
}
function play(ids,index=0){
  if(!ids.length)return toast(tr('EmptyList'))
  db.queue=ids.slice()
  db.queueAll=!!base()&&!query&&!folderMode()&&base().length===ids.length
  db.source=source()
  save();sendQueue('queue',ids,index)
}
function sync(){
  if(db.source===source()&&base()){
    const ids=base()
    if(!db.queue.length)return
    if(db.queueAll)db.queue=ids.slice()
    else{
      const allowed=new Set(ids)
      db.queue=db.queue.filter(id=>allowed.has(id))
    }
    sendQueue('sync',db.queue,Math.max(0,db.queue.indexOf(status.id)))
  }
}
function saveDraw(){save();draw()}
function changeList(){sync();saveDraw()}
function addPlaylist(ids=[]){
  modal=()=>{
    const name=$('newName').value.trim()
    if(!name||db.lists.some(l=>l.name.toLowerCase()===name.toLowerCase())){
      toast(tr(name?'NameUsed':'EnterName'));return false
    }
    db.lists.push({name,ids:ids.slice()})
    if(ids.length)toast(tr('AddedTo',name))
    manage=false;selected.clear();saveDraw()
  }
  sheet(tr('CreateTitle'),'<input id="newName" maxlength="100" placeholder="'+esc(tr('EnterName'))+'">'+label('confirm','Save','','full primary'))
  $('newName').focus()
}
function chooseList(ids){
  choices(tr('PlaylistAdd'),[['plus',tr('CreateMore'),()=>addPlaylist(ids)],...db.lists.map(l=>['list',l.name,()=>{
    const added=addTo(l.ids,ids)
    toast(added?tr('BulkAdded',l.name,added):tr('AlreadyInList'))
    manage=false;selected.clear();changeList()
  }])])
}
function favorite(id){
  if(db.Favorites.includes(id))removeFrom(db,db.Favorites,[id])
  else db.Favorites.push(id)
  if(db.source==='Favorites'){
    db.queue=db.queueAll?db.Favorites.slice():db.queue.filter(x=>db.Favorites.includes(x))
    sendQueue('sync',db.queue,Math.max(0,db.queue.indexOf(status.id)))
  }
  saveDraw()
}
function trackMenu(ids){
  if(!ids.length)return toast(tr('SelectTrack'))
  const id=ids[0],t=db.tracks[id],one=ids.length===1
  choices(one?t.title:tr('Selected',ids.length),[
    one&&['play',tr('PlayThis'),()=>play(shown,shown.indexOf(id))],
    ['plus',tr('PlaylistAddShort'),()=>chooseList(ids)],
    tab!=='Favorites'&&['heart',tr('Favorite'),()=>{toast(tr('AddedFavorites',addTo(db.Favorites,ids)));manage=false;selected.clear();saveDraw()}],
    tab!=='Library'&&['list',tr('Restore'),()=>{addTo(db.Library,ids);ids.forEach(i=>{delete db.skip[i];db.tracks[i].manual=true});toast(tr('Returned'));saveDraw()}],
    one&&['info',tr('FileInfo'),()=>info(t)],
    ['trash',tr(tab==='Favorites'?'RemoveLiked':tab==='Playlists'?'RemovePlaylist':'RemoveLibrary'),()=>{
      function remove(){removeFrom(db,base(),ids);manage=false;selected.clear();changeList()}
      if(one&&!manage)remove()
      else confirmSheet(tr('RemoveTitle'),tr('RemoveConfirm',ids.length),remove)
    }]
  ])
}
function options(){
  choices(tr('Options'),[
    ['locate',tr('Locate'),locate],
    ['export',tr('Export'),()=>{
      if(!shown.length)return toast(tr('EmptyList'))
      pick('export','#EXTM3U\n'+shown.map(id=>pathOf(db.tracks[id]).replace(/[\r\n]/g,'')).join('\n')+'\n')
    }],
    tab==='Library'&&['folder',tr('SortFolders'),()=>{db.Library.sort((a,b)=>pathOf(db.tracks[a]).localeCompare(pathOf(db.tracks[b]),undefined,{numeric:true}));changeList()}],
    tab==='Library'&&db.Library.length>0&&['trash',tr('ClearLibrary'),()=>confirmSheet(tr('ClearLibrary'),tr('ClearConfirm',db.Library.length),()=>{
      removeFrom(db,db.Library,db.Library);clearView();changeList()
    })],
    ['info',tr('Guide'),help],
    ['exit',tr('Exit'),()=>post('exit')]
  ])
}
function locate(){
  const id=status.id
  if(!now())return toast(tr('NoSelection'))
  clearView();folder=null;custom=-1;byFolder=false;page='library'
  if(db.Library.includes(id))tab='Library'
  else if(db.Favorites.includes(id))tab='Favorites'
  else {custom=db.lists.findIndex(l=>l.ids.includes(id));tab=custom<0?'Library':'Playlists'}
  draw();document.querySelector('.current')?.scrollIntoView({block:'center'})
}
function info(t){
  sheet(tr('FileInfo'),'<p>'+esc(tr('ReadingFile'))+'</p>')
  post('info',{uri:t.uri,id:t.id})
}
function showInfo(m){
  const t=db.tracks[m.id]
  if(!t||$('overlay').hidden)return
  const lines=[
    [tr('FileName'),t.file],[tr('FullPath'),pathOf(t)],[tr('FileSize'),(t.size/1048576).toFixed(2)+' MiB'],
    [tr('Modified'),t.mtime?new Date(t.mtime).toLocaleString():null],[tr('Duration'),time(m.duration)],
    [tr('Codec'),m.codec],[tr('SampleRate'),m.rate+' Hz'],[tr('Bitrate'),m.kbps+' kbps'],
    [tr('Channels'),m.channels],[tr('Depth'),+m.bits?m.bits:null],[tr('Pictures'),m.images],
    [tr('EmbeddedLyrics'),m.lyrics?tr('Yes'):tr('No')],[tr('Lyrics'),t.preferred||t.side],
    ...Object.entries(m.tags)
  ].filter(pair=>pair[1]).map(pair=>pair.join('  ·  ')).join('\n\n')
  actions=[['', '',()=>post('copy',{text:pathOf(t)})],['','',()=>post('copy',{text:lines})]]
  sheet(tr('FileInfo'),'<div class="row wrap">'+label('action:0','CopyPath','','soft')+label('action:1','CopyInfo','','soft')+'</div><pre>'+esc(lines)+'</pre>')
}
function help(){
  const text=guide[db.settings.lang]
  sheet('μ 1.0  ·  '+tr('Guide'),text.map(([k,v])=>'<h3>'+esc(tr(k))+'</h3><p>'+esc(v)+'</p>').join('')+
    '<p>FFmpeg 8.0.1 · LGPL 3.0+ · ffmpeg.org<br>JavaCPP Presets · org.bytedeco:ffmpeg:8.0.1-1.5.13</p>'+btn('license','LGPL 3.0','soft'))
}
function range(id,title,min,max,step,val){
  return '<input id="'+id+'" aria-label="'+esc(title)+'" type="range" min="'+min+'" max="'+max+'" step="'+step+'" value="'+val+'">'
}
let systemLevel={},lastRead=0
function readVolume(){
  if(!db.settings.syncVolume)return
  lastRead=Date.now()
  systemLevel=JSON.parse(phone.mediaVolume())
}
function levelState(){
  if(!db.settings.syncVolume)return {min:0,max:100,value:db.volume,muted:db.muted,fixed:false}
  return {min:0,max:1,value:0,muted:false,fixed:true,...systemLevel}
}
function refreshVolume(){
  const {min,max,value,muted,fixed}=levelState()
  const speaker=document.querySelector('[data-op="volume"]')
  const symbol=icon(muted||value===0?'mute':'sound')
  if(speaker&&speaker.dataset.icon!==String(muted||value===0)){
    speaker.innerHTML=symbol
    speaker.dataset.icon=String(muted||value===0)
  }
  if(!$('volume')||$('overlay').hidden)return
  const slider=$('volume'),mute=$('sheet').querySelector('[data-op="mute"]')
  slider.min=min;slider.max=max;slider.value=value
  slider.disabled=mute.disabled=!!fixed
  mute.innerHTML=symbol
  mute.setAttribute('aria-label',tr(muted?'Unmute':'Mute'))
  $('level').textContent=Math.round(100*(value-min)/Math.max(1,max-min))+'%'
  $('fixedVolume').hidden=!fixed
}
function openVolume(){
  readVolume()
  const {min,max,value}=levelState()
  const title=tr(db.settings.syncVolume?'MediaVolume':'AppVolume')
  sheet(title,'<div class="row volume">'+ib('mute','sound','Mute')+range('volume',title,min,max,1,value)+
    '<small id="level"></small></div><p id="fixedVolume" hidden>'+esc(tr('FixedVolume'))+'</p>')
  $('overlay').classList.add('volumePopup')
  refreshVolume()
}
function muteVolume(){
  if(db.settings.syncVolume){
    readVolume()
    if(levelState().fixed)return toast(tr('FixedVolume'))
    post('mediaVolume',{mute:!systemLevel.muted})
    lastRead=0
  }else{
    db.muted=!db.muted;config();save();refreshVolume()
  }
}
function volumeTo(n){
  const {min,max,fixed}=levelState()
  if(fixed)return toast(tr('FixedVolume'))
  const value=Math.max(min,Math.min(max,Math.round(n)))
  if(db.settings.syncVolume){
    systemLevel.value=value
    systemLevel.muted=value===0
    post('mediaVolume',{value})
    lastRead=Date.now()
  }else{
    db.volume=value;db.muted=false
    config();save()
  }
  refreshVolume()
}
function player(){
  const t=now(),u=url(t)
  const lyric=detailLyrics
  const meta=[t.codec?.toUpperCase(),+t.rate?(t.rate/1000)+' kHz':'',+t.kbps?t.kbps+' kbps':''].filter(Boolean).join('  ·  ')
  const nowLabel={en:'Now playing',zh:'正在播放',fr:'En lecture',ja:'再生中',de:'Aktuelle Wiedergabe'}
  const langBtn=ib('lyrics','lyrics','Lyrics',lyric?'active':'')
  $('app').innerHTML=(prefs().blur&&u?'<div class="backdrop"></div>':'')+
    '<header>'+ib('back','down','Back')+'<span class="grow ell center">'+esc(lyric?tr('Lyrics'):nowLabel[prefs().lang])+'</span>'+langBtn+ib('playerMenu','more','Options')+'</header>'+
    '<div class="player">'+(lyric?
      '<div class="row titleLine">'+btn('lyrics',art(t)+description(t),'item')+heart(t.id,'like')+'</div><div class="lyrics" id="lines"></div><div class="row">'+label('pickLyrics','LoadLyrics','plus','grow accent')+ib('follow','locate','Follow')+'</div>':
      '<div class="scroll"><div class="focus">'+btn('lyrics',art(t,true),'full')+
      '<div class="row">'+btn('info',description(t),'item')+heart(t.id,'like')+'</div>'+btn('info',esc(meta||tr('FileInfo')),'sub full')+'</div></div>')+
    '<canvas width="640" height="120" id="spectrum"></canvas>'+
    '<div class="row timeline"><div class="grow">'+range('seek',tr('PlaybackPosition'),0,+t.duration||1,1,status.pos)+
    '<div class="between trackTime"><span id="elapsed">'+time(status.pos)+'</span>'+time(t.duration||0)+'</div></div>'+
    ib('volume','sound','Volume','soft')+'</div>'+
    '<div class="control">'+ib('mode',db.mode,db.mode,'accent')+ib('prev','prev','Previous')+playBtn()+ib('next','next','Next')+ib('queue','list','Library')+'</div></div>'
  if($('app').querySelector('.backdrop'))document.querySelector('.backdrop').style.backgroundImage='url("'+u+'")'
  readVolume();refreshVolume()
  if(lyric)renderLines()
  progress()
}
function requestLines(){
  timed=[];highlight=-1;preview=false;clearTimeout(followTimer)
  const t=now()
  if(t)post('lines',t)
}
function renderLines(){
  let box=$('lines')
  if(!box)return
  const sync=timed.length&&timed[0].ms>=0
  box.innerHTML=timed.length?timed.map((line,i)=>sync?btn('line:'+i,esc(line.text),'line'):'<div class="line">'+esc(line.text)+'</div>').join(''):'<div class="empty">'+esc(tr('NoLyrics'))+'</div>'
  if(sync){
    box.style.paddingBlock=Math.floor(box.clientHeight*.42)+'px'
    box.addEventListener('touchstart',()=>{preview=true;clearTimeout(followTimer)},{passive:true})
    box.addEventListener('touchend',delayFollow)
    box.addEventListener('wheel',()=>{preview=true;delayFollow()},{passive:true})
    box.addEventListener('scroll',()=>{if(preview)delayFollow()})
  }
  highlight=-1
  follow()
}
function delayFollow(){
  clearTimeout(followTimer)
  if(prefs().follow)followTimer=setTimeout(follow,prefs().delay*1000)
}
function follow(){
  preview=false
  clearTimeout(followTimer)
  syncLyrics(true)
}
function syncLyrics(force=false){
  const box=$('lines')
  if(!box)return
  const k=activeCue(timed,status.pos)
  if(k===highlight&&!force)return
  box.children[highlight]?.classList.remove('lit')
  highlight=k
  const item=box.children[k]
  if(!item)return
  item.classList.add('lit')
  if(!preview)box.scrollTo({top:box.scrollTop+item.getBoundingClientRect().top-box.getBoundingClientRect().top-(box.clientHeight-item.offsetHeight)/2,behavior:force?'auto':'smooth'})
}
let seeking=false,bars=Array(32).fill(0)
function progress(){
  const t=now()
  if(!t)return
  if($('bar'))$('bar').style.width=Math.min(100,100*status.pos/(+t.duration||1))+'%'
  if(!$('seek'))return
  if(!seeking){$('seek').value=status.pos;$('elapsed').textContent=time(status.pos)}
  const c=$('spectrum').getContext('2d')
  c.clearRect(0,0,640,120)
  c.fillStyle=getComputedStyle($('app')).getPropertyValue('--a')
  bars.forEach((level,i)=>{
    const n=bars[i]=Math.max(level*.76,status.playing?status.levels?.[i]||0:0)
    c.fillRect(4+i*20,114-n*1.1,12,4+n*1.1)
  })
  syncLyrics()
}
function poll(){
  if(document.hidden)return
  const next=JSON.parse(phone.status())
  if(next.id===undefined)return
  const changed=status.id!==next.id
  const toggle=status.playing!==next.playing
  status=next
  if(next.error)toast(tr(next.error))
  if(db.settings.syncVolume&&page==='player'&&Date.now()-lastRead>=250){
    readVolume();refreshVolume()
  }
  if(changed){requestLines();if(page!=='settings')draw()}
  else if(toggle){
    const b=document.querySelector('[data-op="toggle"]')
    if(b)b.outerHTML=playBtn()
  }
  progress()
}


const bandsHz=[31,62,125,250,500,1000,2000,4000,8000,16000]
function curve(s){return s.eqEnabled?s.bands:[]}
function previewEq(){post('previewEq',{eq:curve(draft||db.settings)})}
function dbLabel(n){return (n>0?'+':'')+n+' dB'}
function bandStyle(value){
  return '--lo:'+Math.min(50,50+value*50/12)+'%;--hi:'+Math.max(50,50+value*50/12)+'%'
}
function equalizer(s){
  const rows=bandsHz.map((hz,i)=>{
    const label=hz>=1000?(hz/1000)+' kHz':hz+' Hz'
    return '<div class="row band" style="'+bandStyle(s.bands[i])+'"><label for="band'+i+'">'+label+'</label>'+
      range('band'+i,label,-12,12,1,s.bands[i])+
      '<output for="band'+i+'" id="gain'+i+'">'+dbLabel(s.bands[i])+'</output></div>'
  })
  return checkbox('eqEnabled','EqOn')+'<div class="bands">'+rows.join('')+'</div>'+
    label('flat','Flat','','soft full')+'<p>'+esc(tr('EqTip'))+'</p>'
}
function checkbox(key,label){
  return '<label class="between"><span>'+esc(tr(label))+'</span><input id="'+key+'" type="checkbox" '+(draft[key]?'checked':'')+'></label>'
}
function settings(){
  const s=draft
  let body=''
  if(!pane)body='<label for="lang" class="row">'+icon('globe')+esc(tr('Language'))+'</label><select id="lang">'+Object.entries(langs).map(([k,name])=>'<option value="'+k+'" '+(k===s.lang?'selected':'')+'>'+name+'</option>').join('')+'</select>'+
    menu('pane:Scan','folder',tr('Scan'),tr('MusicFolders')+' · '+s.roots.length)+
    menu('pane:Appearance','palette',tr('Appearance'),tr(s.scheme))+
    menu('pane:Lyrics','lyrics',tr('Lyrics'),s.follow?s.delay+' s':tr('No'))+
    menu('pane:Equalizer','settings',tr('Equalizer'),tr(s.eqEnabled?'Yes':'No'))+
    menu('pane:BackgroundPlay','sound',tr('BackgroundPlay'),tr(s.background?'Yes':'No'))+
    checkbox('syncVolume','SyncVolume')+'<p>'+esc(tr('SyncHelp'))+'</p>'+
    menu('help','info',tr('Guide'),'μ 1.0')
  if(pane==='Scan')body='<h3>'+esc(tr('MusicFolders'))+'</h3>'+
    (s.roots.length?s.roots.map((r,i)=>'<div class="between"><p>'+esc(r.name)+'</p>'+ib('removeRoot:'+i,'close','StopScan')+'</div>').join(''):'<p>'+esc(tr('EmptyFolders'))+'</p>')+
    label('root','AddFolder','plus','full soft')+checkbox('auto','AutoScan')+'<p>'+esc(tr('AutoScanInfo'))+'</p>'+
    '<div class="options">'+['Quick','Full'].map((k,i)=>label('scanMode:'+i,k,'',s.full===!!i?'active':'soft')).join('')+'</div>'+
    '<p>'+esc(tr(s.full?'FullInfo':'QuickInfo'))+'</p>'+label('scanNow','ScanNow','folder','full primary')+
    '<h3>'+esc(tr('ManualTracks'))+'</h3><p>'+esc(tr('ManualInfo'))+'</p>'+label('missing','RemoveMissing','trash','full soft')+'<p id="report">'+esc(scanReport)+'</p>'
  if(pane==='Equalizer')body=equalizer(s)
  if(pane==='BackgroundPlay')body=checkbox('background','BackgroundPlay')+'<p>'+esc(guide[s.lang].find(e=>e[0]==='BackgroundPlay')[1])+'</p>'
  if(pane==='Lyrics')body=checkbox('follow','FollowLyrics')+'<p>'+esc(tr('FollowOff'))+'</p><div class="between">'+esc(tr('Delay'))+'<span id="seconds">'+s.delay+' s</span></div>'+
    range('delay',tr('Delay'),.5,15,.5,s.delay)+label('resetLyrics','ResetLyrics','','soft')
  if(pane==='Appearance')body='<div class="options">'+[...Object.keys(themes),'Custom'].map(k=>btn('theme:'+k,'<span class="swatch" style="background:'+(themes[k]||s.custom)[0]+';border:5px solid '+(themes[k]||s.custom)[2]+'"></span>'+esc(tr(k)),s.scheme===k?'active':'soft')).join('')+
    '</div><h3>'+esc(tr('CustomColors'))+'</h3><div class="options">'+['BaseColor','TextColor','AccentColor'].map((k,i)=>btn('color:'+i,'<span class="swatch" style="background:'+(themes[s.scheme]||s.custom)[i]+'"></span>'+esc(tr(k)),editing===i?'active':'soft')).join('')+
    '</div><p>'+esc(tr('EditColor'))+'</p><input id="hex" value="'+(themes[s.scheme]||s.custom)[editing]+'" maxlength="7">'+
    rgb((themes[s.scheme]||s.custom)[editing]).map((n,i)=>'<div class="row">'+'RGB'[i]+range('rgb'+i,'RGB'[i],0,255,1,n)+'</div>').join('')+
    '<p>'+esc(tr('Contrast'))+'</p>'+label('resetColors','ResetColors','','soft')+checkbox('blur','Blur')+
    '<h3>'+esc(tr('CoverFolder'))+'</h3><p>'+esc(tr('CoverHint'))+'</p><p>'+esc(s.photos?.name||tr('NotSet'))+'</p>'+
    '<div class="row wrap">'+label('pictures','ChooseFolder','folder','soft')+label('noPictures','Clear','','soft')+'</div>'
  return head(tr(pane||'Settings'))+'<div class="scroll prefs" id="prefs">'+body+'</div><div class="footer">'+label('cancel','Cancel','','soft')+label('save','Save','','primary')+'</div>'
}
function openPrefs(key=''){
  page='settings';draft=jsonCopy(db.settings);pane=key;scanReport='';draw()
}
function applyPrefs(manual){
  if($('hex')&&!/^#?[0-9a-f]{6}$/i.test($('hex').value))return toast(tr('InvalidHex'))
  db.settings=draft;draft=null;page='library';pane=''
  config(true);save();draw();monitor();loadArt();scan(manual)
}
function monitor(){post('watch',{roots:db.settings.auto?roots():[]})}
function loadArt(){
  pictures=[];randomArt={}
  if(db.settings.photos)post('artFolder',{uri:db.settings.photos.uri})
}
function scan(manual=false){
  if(scanning||!roots().length||(!manual&&!db.settings.auto))return
  scanning=true;lastScan=Date.now()
  const full=db.settings.full
  const known={}
  if(!full)for(const id in db.tracks)known[id]=1
  if(manual)toast(tr('Scanning'))
  post('scan',{roots:roots(),known,full,manual})
}
function receive(op,data){
  switch(op){
    case 'resume':poll();if(Date.now()-lastScan>10000)scan();return
    case 'check':scan();return
    case 'root':
      if(draft&&!draft.roots.find(r=>r.uri===data.uri)){draft.roots.push(data);draw()}return
    case 'pictures':if(draft){draft.photos=data;draw()}return
    case 'artFolder':
      if(data.root===db.settings.photos?.uri){
        pictures=data.photos
        if(!pictures.length)toast(tr('NoImages'))
        draw()
      }return
    case 'folder':
    case 'music':{
      const result=merge(db,data)
      const incoming=op==='folder'?pendingLists:data.lists||[]
      pendingLists=[]
      let missing=0
      for(const l of incoming){
        const r=importList(db,l)
        if(r.missing)pendingLists.push(l)
        missing+=r.missing
        result.count+=r.ids.length
      }
      toast(missing||data.errors||data.complete===false?tr('ReadError'):result.count?tr('Added',result.count):tr('NoNew'))
      if(missing)sheet(tr('ImportTitle'),'<p>'+esc(guide[db.settings.lang].find(e=>e[0]==='Playlists')[1])+'</p>'+label('linkFolder','AddFolder','folder','primary full'))
      clearView();byFolder=false;folder=null;custom=-1;tab='Library'
      changeList();return
    }
    case 'scan':{
      scanning=false
      let added=0,removed=0,updated=0,skipped=0
      for(const result of data.results){
        if(!roots().includes(result.root))continue
        const r=merge(db,result,true,data.full,data.manual)
        added+=r.count;removed+=r.removed;updated+=r.updated
        if(!result.complete)skipped++
      }
      if(data.manual||added||removed||skipped)toast(tr(data.full?'FullResult':'QuickResult',added,updated)+(removed?tr('MissingRemoved',removed):'')+(skipped?tr('Unavailable',skipped):''))
      if(db.source==='Library')refreshLibraryQueue()
      saveDraw();return
    }
    case 'missing':
      removeFrom(db,db.Library,data.removed)
      scanReport=data.total?(data.removed.length?tr('Checked',data.total)+tr('MissingRemoved',data.removed.length):tr('CheckedOK',data.total)):tr('NoManual')
      if($('report'))$('report').textContent=scanReport
      toast(scanReport);refreshLibraryQueue();save();return
    case 'lyrics':
      if(data.target!==status.id||!now())return toast(tr('TrackChanged'))
      now().preferred=data.uri;save();requestLines();return
    case 'lines':if(status.id===data.id){timed=parseLyrics(data.text);renderLines()}return
    case 'info':showInfo(data);return
    case 'ScanError':scanning=false;break
  }
  toast(tr(op))
}
function refreshLibraryQueue(){
  if(db.source!=='Library'||!db.queue.length)return
  const available=new Set(db.Library)
  db.queue=db.queueAll?db.Library.slice():db.queue.filter(id=>available.has(id))
  sendQueue('sync',db.queue,Math.max(0,db.queue.indexOf(status.id)))
}
function back(){
  if(drag){finishDrag(false);return}
  if(!$('overlay').hidden){closeSheet();return}
  if(page==='settings'){
    if(pane){pane='';draw()}
    else act('cancel')
    return
  }
  if(page==='player'){
    if(preview){follow();return}
    page='library';draw();return
  }
  if(manage){act('manage');return}
  if(query){act('clear');return}
  if(folder!==null||custom>=0){act('up');return}
  if(tab!=='Library'||byFolder){byFolder=false;act('tab:Library');return}
  post('minimize')
}
function act(op){
  const [key,arg]=op.split(':'),i=+arg,id=shown[i],g=groups[i]
  switch(key){
    case 'action':closeSheet();actions[i][2]();return
    case 'confirm':if(modal&&modal()!==false)closeSheet();return
    case 'back':back();return
    case 'close':closeSheet();return
    case 'settings':openPrefs();return
    case 'scanSettings':openPrefs('Scan');return
    case 'add':choices(tr('ImportTitle'),[['note',tr('AddMusic'),()=>pick('music')],['folder',tr('AddFolder'),()=>pick('folder')],['settings',tr('Scan'),()=>openPrefs('Scan')]]);return
    case 'linkFolder':closeSheet();pick('folder');return
    case 'music':case 'folder':case 'root':case 'pictures':pendingLists=[];closeSheet();pick(key);return
    case 'options':options();return
    case 'tab':tab=arg;custom=-1;folder=null;clearView();draw();return
    case 'folders':byFolder=!byFolder;folder=null;clearView();draw();return
    case 'group':if(folderMode())folder=g.name;else custom=g.index;clearView();draw();return
    case 'groupPlay':play(g.ids);return
    case 'delete':confirmSheet(tr('DeleteTitle'),tr('DeleteConfirm',g.name),()=>{db.lists.splice(g.index,1);saveDraw()});return
    case 'up':folder=null;custom=-1;clearView();draw();return
    case 'clear':query='';$('search').value='';rows();return
    case 'new':addPlaylist();return
    case 'manage':manage=!manage;selected.clear();rows();return
    case 'select':if(shown.every(id=>selected.has(id)))selected.clear();else shown.forEach(id=>selected.add(id));rows();return
    case 'bulk':trackMenu([...selected]);return
    case 'track':
      if(!manage){play(shown,i);return}
      if(selected.has(id))selected.delete(id);else selected.add(id)
      rows();return
    case 'heart':favorite(id);return
    case 'like':favorite(status.id);return
    case 'menu':trackMenu([id]);return
    case 'info':if(now())info(now());return
    case 'help':help();return
    case 'license':fetch('lgpl.txt').then(r=>r.text()).then(t=>sheet('LGPL 3.0','<pre>'+esc(t)+'</pre>'));return
    case 'playAll':play(shown);return
    case 'toggle':if(!now()){play(shown);return}post('toggle');return
    case 'prev':case 'next':post(key);return
    case 'details':page='player';detailLyrics=false;draw();return
    case 'lyrics':detailLyrics=!detailLyrics;draw();return
    case 'line':seek(timed[i].ms);return
    case 'follow':follow();return
    case 'pickLyrics':pick('lyrics',status.id);return
    case 'playerMenu':choices(now().title,[
      ['plus',tr('PlaylistAddShort'),()=>chooseList([status.id])],
      ['info',tr('FileInfo'),()=>info(now())],
      ['lyrics',tr('LoadLyrics'),()=>pick('lyrics',status.id)],
      ['locate',tr('AutoLyrics'),()=>{delete now().preferred;save();requestLines()}],
      ['settings',tr('Settings'),()=>openPrefs()],
      ['sound',tr('Volume'),openVolume]
    ]);return
    case 'queue':locate();return
    case 'mode':{
      const modes=['RepeatAll','RepeatOne','Shuffle','Sequential']
      db.mode=modes[(modes.indexOf(db.mode)+1)%4]
      config();save();toast(tr(db.mode))
      document.querySelector('[data-op="mode"]').outerHTML=ib('mode',db.mode,db.mode,'accent')
      return
    }
    case 'volume':openVolume();return
    case 'mute':muteVolume();return
    case 'flat':draft.bands.fill(0);previewEq();draw();return
    case 'pane':pane=arg;draw();$('prefs').scrollTop=0;return
    case 'cancel':draft=null;previewEq();page='library';draw();return
    case 'save':applyPrefs(false);return
    case 'theme':draft.scheme=arg;break
    case 'color':editing=i;break
    case 'resetColors':draft.scheme='Black';draft.custom=defaults().custom;break
    case 'resetLyrics':draft.delay=3;draft.follow=true;break
    case 'noPictures':draft.photos=null;break
    case 'scanMode':draft.full=!!i;break
    case 'removeRoot':draft.roots.splice(i,1);break
    case 'scanNow':applyPrefs(true);return
    case 'missing':
      $('report').textContent=tr('Checking')
      post('missing',{items:db.Library.map(id=>db.tracks[id]).filter(t=>t.manual)})
      return
  }
  draw()
}


function seek(ms){status.pos=Math.max(0,ms);post('seek',{ms:status.pos});follow();progress()}

function customColor(value){
  if(draft.scheme!=='Custom'){draft.custom=themes[draft.scheme].slice();draft.scheme='Custom'}
  draft.custom[editing]=value
  theme()
  document.querySelectorAll('[data-op^="theme:"]').forEach(b=>b.className=b.dataset.op==='theme:Custom'?'active':'soft')
  document.querySelector('[data-op="color:'+editing+'"] .swatch').style.background=value
}
document.addEventListener('input',e=>{
  const {id,value,checked}=e.target
  if(id==='search'){query=value;rows();$('list').scrollTop=0}
  else if(id==='seek'){seeking=true;$('elapsed').textContent=time(value)}
  else if(id==='volume')volumeTo(+value)
  else if(id==='eqEnabled'){draft.eqEnabled=checked;previewEq()}
  else if(/^band[0-9]$/.test(id)){
    const i=+id.slice(4)
    draft.bands[i]=+value
    $('gain'+i).textContent=dbLabel(+value)
    e.target.parentElement.style.cssText=bandStyle(+value)
    $('eqEnabled').checked=draft.eqEnabled=true
    previewEq()
  }
  else if(id==='delay'){draft.delay=+value;$('seconds').textContent=value+' s'}
  else if(id==='hex'&&/^#?[0-9a-f]{6}$/i.test(value)){
    const color='#'+value.replace('#','')
    customColor(color);rgb(color).forEach((n,i)=>$('rgb'+i).value=n)
  }else if(id.startsWith('rgb')){
    const value=hex([0,1,2].map(i=>+$('rgb'+i).value))
    $('hex').value=value;customColor(value)
  }else if(e.target.type==='checkbox')draft[id]=checked
})
document.addEventListener('change',e=>{
  if(e.target.id==='lang'){draft.lang=e.target.value;draw()}
  if(e.target.id==='seek'){seeking=false;seek(+e.target.value)}
})
document.addEventListener('keydown',e=>{
  if(e.key==='Escape'){e.preventDefault();back();return}
  if(e.target.matches('input:not([type=range]),select')){
    if(e.key==='Enter'&&e.target.id==='search'){e.target.blur();play(shown)}
    if(e.key==='Enter'&&e.target.id==='newName')act('confirm')
    return
  }
  if(!$('overlay').hidden)return
  if(e.target.matches('.band input'))return
  const k=e.key.toLowerCase()
  if(k===' '||k==='m')act(k===' '?'toggle':'mute')
  else if(e.ctrlKey&&k==='o')pick('music')
  else if(e.ctrlKey&&k==='f')$('search')?.focus()
  else if(k==='arrowright'||k==='arrowleft'){
    const plus=k==='arrowright'
    if(e.ctrlKey)act(plus?'next':'prev')
    else if(now())seek(status.pos+(plus?5000:-5000))
  }else if(k==='arrowup'||k==='arrowdown'){
    readVolume()
    volumeTo(levelState().value+(k==='arrowup'?1:-1)*(db.settings.syncVolume?1:5))
  }
  else return
  e.preventDefault()
})
let blockTap=false
document.addEventListener('click',e=>{
  if(blockTap){blockTap=false;return}
  if(e.target===$('overlay'))return closeSheet()
  const b=e.target.closest('[data-op]')
  if(b)act(b.dataset.op)
})
document.addEventListener('error',e=>{if(e.target.tagName==='IMG')e.target.remove()},true)
document.addEventListener('contextmenu',e=>e.preventDefault())
document.addEventListener('touchstart',e=>{
  blockTap=false
  const row=e.target.closest('[data-row]')
  if(!row||!simple()||manage||!e.target.closest('.item'))return
  const y=e.touches[0].clientY
  drag={row,y,from:+row.dataset.row,to:+row.dataset.row}
  drag.timer=setTimeout(()=>{
    if(!drag)return
    drag.active=true
    row.classList.add('dragging');blockTap=true
    drag.scroll=setInterval(()=>{
      if(!drag||!$('list'))return
      const area=$('list').getBoundingClientRect()
      if(drag.y<area.top+36)$('list').scrollTop-=9
      if(drag.y>area.bottom-36)$('list').scrollTop+=9
      const to=document.elementFromPoint(innerWidth/2,Math.min(area.bottom-8,Math.max(area.top+8,drag.y)))?.closest('[data-row]')
      if(to&&drag.to!==+to.dataset.row){
        drag.to=+to.dataset.row
        document.querySelectorAll('[data-row]').forEach(r=>r.style.boxShadow='')
        to.style.boxShadow='inset 0 '+(drag.to>drag.from?'-2':'2')+'px var(--a)'
      }
    },32)
  },380)
},{passive:true})
document.addEventListener('touchmove',e=>{
  if(!drag)return
  const y=e.touches[0].clientY
  if(!drag.active){if(Math.abs(y-drag.y)>7)finishDrag(false);return}
  e.preventDefault();drag.y=y
},{passive:false})
function finishDrag(commit){
  if(!drag)return
  const {timer,scroll,from,to,active}=drag
  clearTimeout(timer);clearInterval(scroll);drag=null
  if(!active)return
  if(commit&&simple()&&from!==to){
    const list=base()
    list.splice(to,0,list.splice(from,1)[0]);changeList()
  }else draw()
}
document.addEventListener('touchend',()=>finishDrag(true))
document.addEventListener('touchcancel',()=>{seeking=false;finishDrag(false)})
async function boot(){
  await Promise.all([...Object.keys(langs),'guide'].map(async k=>{
    const data=await (await fetch(k+'.json')).json()
    if(k==='guide')guide=data
    else words[k]=data
  }))
  const audio=await (await fetch('audio.json')).json()
  for(const lang of Object.keys(langs)){
    Object.assign(words[lang],audio[lang])
    guide[lang].push(['Volume',audio[lang].SoundHelp],['Equalizer',audio[lang].EqHelp])
  }
  db=Object.assign(fresh(),JSON.parse(phone.load()))
  db.settings=Object.assign(defaults(),db.settings)
  status=Object.assign(status,JSON.parse(phone.status()))
  draw();config(true);requestLines();monitor();loadArt();scan()
  setInterval(poll,90)
  setInterval(()=>{if(!document.hidden&&Date.now()-lastScan>90000)scan()},95000)
}
boot().catch(e=>{$('app').textContent='μ · '+e.message})
