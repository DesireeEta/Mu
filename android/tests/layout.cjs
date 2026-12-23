const http=require('node:http'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict')
const {spawn}=require('node:child_process')
const root=path.resolve(__dirname,'../..')
const out=path.join(root,'.build/android')
const stage=fs.readdirSync(out).filter(f=>f.startsWith('stage-')&&fs.existsSync(path.join(out,f,'assets/icon.png')))[0]
const server=http.createServer((req,res)=>{
  const name=path.basename(req.url)
  if(!/^[a-z]+\.(js|css|json|png|html)$/.test(name)){res.writeHead(404);return res.end()}
  let file=path.join(root,'android/ui',name)
  if(name==='icon.png')file=path.join(out,stage,'assets/icon.png')
  else if(!fs.existsSync(file))file=path.join(root,'src/Locales',name)
  if(!fs.existsSync(file)){res.writeHead(404);return res.end()}
  res.setHeader('Content-Type',({js:'application/javascript',css:'text/css',html:'text/html',json:'application/json',png:'image/png'})[name.split('.').pop()])
  res.end(fs.readFileSync(file))
})
const delay=ms=>new Promise(r=>setTimeout(r,ms))
const profile=path.join(out,'edge-'+Date.now())
const chrome=process.env.EDGE||'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'
const edge=spawn(chrome,['--headless=new','--disable-gpu','--no-first-run','--disable-background-networking','--disable-extensions','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],{windowsHide:true,stdio:'ignore'})
const errs=[]
async function test(){
  await new Promise(r=>server.listen(0,'127.0.0.1',r))
  let dev=path.join(profile,'DevToolsActivePort')
  for(let i=0;i<150&&!fs.existsSync(dev);i++)await delay(100)
  const port=fs.readFileSync(dev,'utf8').split('\n')[0]
  const tabs=await(await fetch('http://127.0.0.1:'+port+'/json/list')).json()
  const ws=new WebSocket(tabs.find(t=>t.type==='page').webSocketDebuggerUrl)
  await new Promise(r=>ws.onopen=r)
  let id=0,callbacks={}
  ws.onmessage=e=>{
    const m=JSON.parse(e.data)
    if(m.id)callbacks[m.id](m.result||m.error)
    if(m.method==='Runtime.exceptionThrown')errs.push(m.params.exceptionDetails.exception.description)
  }
  const call=(method,params={})=>new Promise(r=>{callbacks[++id]=r;ws.send(JSON.stringify({method,params,id}))})
  const run=async expression=>{
    const obj=await call('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true})
    if(obj.exceptionDetails)throw Error(obj.exceptionDetails.exception.description)
    return obj.result.value
  }
  const size=(width,height)=>call('Emulation.setDeviceMetricsOverride',{width,height,mobile:true,deviceScaleFactor:1})
  const shot=async name=>{
    const {data}=await call('Page.captureScreenshot',{format:'png'})
    fs.writeFileSync(path.join(out,name+'.png'),Buffer.from(data,'base64'))
  }
  await call('Runtime.enable')
  await call('Page.enable')
  await call('Page.addScriptToEvaluateOnNewDocument',{source:
    'window.memory="{}",window.mock={playing:false,id:"",pos:0},window.events=[];window.media={min:0,max:15,value:8,muted:false,fixed:false};window.phone={mediaVolume:()=>JSON.stringify(media),load:()=>memory,save:x=>memory=x,status:()=>JSON.stringify(mock),post:(k,d)=>{events.push(k);let x=JSON.parse(d);if(k==="mediaVolume"){if("value" in x)media.value=x.value;if("mute" in x)media.muted=x.mute}if(k==="previewEq")window.curvePreview=x.eq;if(k==="queue")mock={id:x.items[x.index].id,playing:true,pos:5000};if(k==="toggle")mock.playing=!mock.playing;if(k==="seek")mock.pos=x.ms}}'
  })
  await size(390,844)
  await call('Page.navigate',{url:'http://127.0.0.1:'+server.address().port+'/index.html'})
  for(let i=0;i<100&&!await run('!!document.querySelector("nav")');i++)await delay(60)
  assert.ok(await run('!!document.querySelector("nav")'),JSON.stringify(errs)+await run('document.body.innerText'))
  await shot('empty')
  await run('act("settings");$("lang").value="zh";$("lang").dispatchEvent(new Event("change",{bubbles:true}));act("save")')
  assert.equal(await run('JSON.parse(memory).settings.lang'),'zh')
  await run('receive("music",{tracks:Array.from({length:18},(_,i)=>({id:"id"+i,uri:"content://"+i,file:i+".flac",title:i===0?"星辰与大海":"<b>Title</b> — long song name ".repeat(3)+i,artist:"Artist",album:"Moonlight",duration:201000,codec:"flac",rate:44100,kbps:919,dir:"Music/Live",root:""}))});act("track:0");poll();act("heart:0")')
  assert.equal(await run('db.Favorites.length'),1)
  await run('act("manage");act("track:1");act("track:2");act("bulk");act("action:0");act("action:0");$("newName").value="Morning";act("confirm")')
  assert.equal(await run('db.lists[0].ids.length'),2)
  await run('act("settings");act("pane:Scan");receive("root",{uri:"content://root",name:"Music/Music".repeat(8)});act("cancel")')
  assert.equal(await run('db.settings.roots.length'),0)
  await run('act("details");act("lyrics");receive("lines",{id:"id0",text:"[00:01]first\\n[00:04]second\\n[01:15]last"});act("line:2")')
  assert.equal(await run('mock.pos'),75000)
  assert.equal(await run("!!$('volume')"),false)
  await run("act('playerMenu');act('action:'+(actions.length-1))")
  assert.equal(await run("!$('overlay').hidden&&document.querySelectorAll('#volume').length===1"),true)
  await run("$('volume').value=100;$('volume').dispatchEvent(new Event('input',{bubbles:true}));act('mute')")
  assert.equal(await run("db.muted&&db.volume===100&&$('level').textContent==='100%'"),true)
  await run("act('mute');back();$('toast').hidden=true;act('settings');$('syncVolume').click();act('cancel')")
  assert.equal(await run("!db.settings.syncVolume&&!db.muted&&page==='library'"),true)
  await run("act('settings');$('syncVolume').click();act('save');act('details');act('volume')")
  assert.equal(await run("db.settings.syncVolume&&+$('volume').value===8&&!events.includes('mediaVolume')"),true)
  await run("volumeTo(7);media.value===7||(()=>{throw Error('write')})();media.value=9;lastRead=0;poll()")
  assert.equal(await run("+$('volume').value===9&&$('level').textContent==='60%'"),true)
  await run("act('mute');lastRead=0;poll()")
  assert.equal(await run("media.muted"),true)
  await run("act('mute');back();act('settings');$('syncVolume').click();act('save');act('details');act('volume')")
  assert.equal(await run("+$('volume').value===100&&media.value===9&&!media.muted"),true)
  await run("back();act('settings');act('pane:Equalizer');$('band0').value=8;$('band0').dispatchEvent(new Event('input',{bubbles:true}))")
  assert.equal(await run("curvePreview[0]===8&&draft.eqEnabled&&!db.settings.eqEnabled"),true)
  await run("act('cancel')")
  assert.equal(await run("curvePreview.length===0&&!db.settings.eqEnabled"),true)
  await run("act('settings');act('pane:Equalizer');$('band9').value=-12;$('band9').dispatchEvent(new Event('input',{bubbles:true}));act('save')")
  assert.equal(await run("JSON.parse(memory).settings.bands[9]===-12&&db.settings.eqEnabled"),true)
  await run("act('settings');act('pane:Equalizer');act('flat');act('save')")
  assert.equal(await run("db.settings.bands.every(n=>n===0)"),true)
  const volumeCheck=`(()=>{
    const rect=selector=>document.querySelector(selector).getBoundingClientRect()
    const b=rect('[data-op="volume"]'),seek=rect('#seek')
    if($('volume')||b.left<seek.right||b.width<44||b.height<44||b.top<innerHeight/2)return false
    act('volume')
    const slider=rect('#volume'),panel=rect('#sheet')
    return slider.width>100&&slider.height>=44&&slider.top>innerHeight/2&&
      slider.bottom<innerHeight-64&&panel.bottom<=innerHeight-70&&panel.left>=10&&
      panel.right<=innerWidth-10&&rect('.control').bottom<=innerHeight-12
  })()`
  const check='[...document.querySelectorAll("main,header,.row,nav,.control,.track,.tile,.mini,.menu,.options,.footer,.scroll,#sheet,button")].filter(e=>e.clientWidth&&e.scrollWidth>e.clientWidth+2&&!e.matches(".ell")).map(e=>e.tagName+"."+e.className+" "+e.clientWidth+"/"+e.scrollWidth).slice(0,4)'
  const cases=[
    'closeSheet();draft=null;page="library";byFolder=false;tab="Library";custom=-1;query="";draw()',
    'act("manage")','act("manage");act("tab:Favorites")','act("tab:Playlists")',
    'act("details")','act("lyrics")','act("settings")','act("pane:Scan")',
    'act("pane:Appearance")','act("pane:Lyrics")','act("pane:BackgroundPlay")',
    'act("cancel");act("options")','closeSheet();act("tab:Library");act("menu:1")',
    'closeSheet();query="zzzzzz";draw()','act("settings");act("pane:Equalizer")'
  ]
  let count=0
  for(const [w,h] of [[320,480],[320,568],[360,640],[390,844],[400,821],[412,915],[480,800]]){
    await size(w,h)
    for(const lang of ['en','zh','de','fr','ja']){
      await run('db.settings.lang="'+lang+'"')
      for(const [i,code] of cases.entries()){
        const bad=await run(code+';'+check)
        if(bad.length)errs.push([w,lang,i,bad])
        if(i===4||i===5){
          if(!await run(volumeCheck))errs.push([w,h,lang,i,'volume placement'])
          const popupIssues=await run(check)
          if(popupIssues.length)errs.push([w,h,lang,i,popupIssues])
          if(w===400&&lang==='zh')await shot('popup'+i)
          await run('closeSheet()')
          count++
        }
        if(i===14){
          if(!await run("document.querySelectorAll('.band input').length===10&&Array.from(document.querySelectorAll('.band input')).every(el=>el.clientWidth>98)"))errs.push([w,h,lang,i,'bands'])
          if(w===400&&lang==='zh')await shot('equalizer')
        }
        if((i===4||i===5)&&w===400&&lang==='zh')await shot('volume'+i)
        if(w===360&&lang==='zh'&&[0,4,5,8].includes(i))await shot('page'+i)
        if(w===320&&lang==='de'&&[0,7].includes(i))await shot('small'+i)
        count++
      }
    }
  }
  console.log(count,'layout cases. Issues:',errs.length,JSON.stringify(errs.slice(0,6)))
  assert.equal(errs.length,0)
  ws.send(JSON.stringify({id:++id,method:'Browser.close'}))
  ws.close()
}
test().catch(e=>{console.error(e,errs.slice(0,2));process.exitCode=1}).finally(()=>{edge.kill();server.close();setTimeout(()=>process.exit(process.exitCode||0),200)})
