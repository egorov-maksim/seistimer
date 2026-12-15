function eventOffsets(events){
 const by=new Map(events.map(e=>[e.id,e])), memo=new Map();
 function resolve(id,seen=new Set()){if(memo.has(id))return memo.get(id);if(seen.has(id)||!by.has(id))return NaN;const e=by.get(id);const a=e.anchor==='SS'?'ss':e.anchor;const base=a==='SOL'||a==='Repeat'?0:resolve(a,new Set([...seen,id]));const n=base+Number(e.offsetMinutes);memo.set(id,n);return n;}
 events.forEach(e=>resolve(e.id));return memo;
}
function sortConfigEvents(){const m=eventOffsets(configDraft.events);configDraft.events.sort((a,b)=>(m.get(a.id)-m.get(b.id))||0);for(let k=0;k<configDraft.events.length;k++){for(let i=0;i<configDraft.events.length;i++){const e=configDraft.events[i],a=e.anchor==='SS'?'ss':e.anchor,j=configDraft.events.findIndex(x=>x.id===a);if(j>i&&m.get(e.id)===m.get(a)){const [ref]=configDraft.events.splice(j,1);configDraft.events.splice(i,0,ref);}}}return m;}
function referenceOptions(e,i,esc){const es=configDraft.events;const a=e.anchor==='SS'?'ss':e.anchor;const options=[{id:'Repeat',label:'Repeating'},{id:'SOL',label:'SOL'},...es.slice(0,i).filter(x=>x.enabled&&x.id!=='sol'&&x.anchor!=='Repeat')];if(!options.some(x=>x.id===a))options.push({id:a,label:'Invalid reference: '+a});return options.map(x=>`<option value="${esc(x.id==='ss'?'SS':x.id)}" ${x.id===a?'selected':''}>${esc(x.label)}</option>`).join('');}
function normalizeSnapshot(snapshot){try{const saved=JSON.parse(snapshot),current=configDraft;try{configDraft=saved;sortConfigEvents();return JSON.stringify(saved);}finally{configDraft=current;}}catch{return snapshot;}}
function previewOffset(n){return Number.isFinite(n)?'SOL '+(n>=0?'+':'')+n+' min':'Invalid timing';}
let configDraft=null, configProfiles={}, configTab='events', chosenProfile='', configSavedSnapshot='';
const profileFetch=async(url,options)=>{const r=await fetch(url,options);if(!r.ok)throw Error('HTTP '+r.status+': '+await r.text());return r.status===204||r.headers.get("content-length")==="0"?null:r.json()};
function draftFromState(){return {id:'',name:'Standard Seismic Operation',preMinutes:state.preMinutes,softMinutes:state.softMinutes,maxSsMinutes:state.maxSsMinutes,warningSeconds:state.warningSeconds??60,useUtc:state.useUtc!==false,preWatchStartEventId:state.preWatchStartEventId??null,clearanceEventId:state.clearanceEventId??'',preventEventId:state.preventEventId??null,events:structuredClone(state.events||[])};}
async function openConfig(){configTab='events';try{configProfiles=await profileFetch('/api/profiles')||{};}catch(e){alert('Cannot load saved configurations: '+e.message);return;}chosenProfile=(state.activeProfileId && configProfiles[state.activeProfileId])?state.activeProfileId:'';configDraft=chosenProfile?structuredClone(configProfiles[chosenProfile]):draftFromState();configSavedSnapshot=JSON.stringify(configDraft);document.getElementById('settingsModal').classList.add('show');paintConfig();}
function syncConfig(){const d=document.getElementById('configDialog');if(!d||!configDraft)return;if(d.querySelector('#profileUtc'))configDraft.useUtc=d.querySelector('#profileUtc').checked;const read=id=>d.querySelector('#'+id)?.value;for(const [k,id] of [['name','configName'],['preMinutes','configPre'],['softMinutes','configSoft'],['maxSsMinutes','configMax'],['warningSeconds','configWarning']]){const v=read(id);if(v!==undefined)configDraft[k]=k==='name'?v:Number(v)};for(const k of ['preWatchStartEventId','clearanceEventId','preventEventId']){const v=read(k);if(v!==undefined)configDraft[k]=v||null;}d.querySelectorAll('[data-ev]').forEach(el=>{const i=Number(el.dataset.ev),key=el.dataset.key;if(configDraft.events[i])configDraft.events[i][key]=key==='enabled'?el.checked:['offsetMinutes','repeatMinutes'].includes(key)?Number(el.value):key==='fromActual'?el.checked:el.value});}
function normalizeRemovedInterlocks(){const keys=["preWatchStartEventId","clearanceEventId","preventEventId"];if(keys.every(k=>!configDraft[k]||!configDraft.events.some(e=>e.id===configDraft[k])))keys.forEach(k=>configDraft[k]=null);}
function paintConfig(){normalizeRemovedInterlocks();const d=document.getElementById('configDialog');if(!d)return;const offsets=sortConfigEvents();configSavedSnapshot=normalizeSnapshot(configSavedSnapshot);const esc=x=>String(x).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));d.innerHTML=`<div class="config-header"><h2>⚙ SeisTimer Configuration</h2></div><div class="config-toolbar"><label>Saved profiles<select id="profileSelect"><option value="">Choose saved configuration</option>${Object.values(configProfiles).map(p=>`<option value="${esc(p.id)}" ${chosenProfile===p.id?'selected':''}>${esc(p.name)}</option>`).join('')}</select></label><button class="btn" id="deleteProfile">Delete</button></div><label>Configuration name<input id="configName" maxlength="80" value="${esc(configDraft.name)}"></label><div class="config-tabs"><button class="btn ${configTab==='events'?'selected':''}" data-tab="events">Events</button><button class="btn ${configTab==='timing'?'selected':''}" data-tab="timing">Timing</button><button class="btn ${configTab==='alerts'?'selected':''}" data-tab="alerts">Alerts</button></div><div class="config-content">${configTab==='events'?`<p class="muted">Edit labels, timing anchors and offsets. All events are optional. Delete unwanted events. Grey rows are legacy disabled events; delete and recreate to enable. Choose Repeating for independent timers.</p><div class="config-events">${configDraft.events.map((e,i)=>`<div class="config-event ${e.enabled?'':'legacy-disabled'} ${e.anchor==='Repeat'?'repeating-row':''}" data-event-id="${esc(e.id)}"><input aria-label="Event name" data-ev="${i}" data-key="label" maxlength="100" value="${esc(e.label)}" ${e.enabled?'':'title="Legacy disabled event; delete and recreate to enable"'}><select data-ev="${i}" data-key="anchor">${referenceOptions(e,i,esc)}</select><input aria-label="Offset minutes" title="Offset minutes" type="number" min="-1440" max="1440" data-ev="${i}" data-key="offsetMinutes" value="${e.offsetMinutes}"><select data-ev="${i}" data-key="role">${['All','Main','ECR','Gunners'].map(r=>`<option ${e.role===r?'selected':''}>${r}</option>`).join('')}</select><div class="repeat-options" ${e.anchor==='Repeat'?'':'hidden'}><label>Interval (minutes)<input type="number" min="1" max="10080" data-ev="${i}" data-key="repeatMinutes" value="${e.repeatMinutes||1}"></label><label>First time (HH:mm)<input data-ev="${i}" data-key="firstTime" value="${esc(e.firstTime||'00:00')}"></label><label><input type="checkbox" data-ev="${i}" data-key="fromActual" ${e.fromActual?'checked':''}> From actual completion</label></div><span class="muted" data-preview title="Calculated relative to SOL">${previewOffset(offsets.get(e.id))}</span><button class="btn" data-remove="${i}" >✕</button></div>`).join('')}</div><button class="btn" id="addEvent">＋ Add event</button> <button class="btn" id="addSol" ${configDraft.events.some(e=>e.id==='sol'&&e.enabled)?'disabled':''}>＋ Add SOL reference</button><button class="btn" id="sdcTest">Load SDC Test draft</button>`:configTab==='timing'?`<label><input type="checkbox" id="profileUtc" ${configDraft.useUtc!==false?'checked':''}> Use UTC (otherwise server local)</label><div class="timing-grid"><label>Minimum MMO/PAM Pre-watch (min)<input type="number" id="configPre" min="1" max="240" value="${configDraft.preMinutes}"></label><label>Soft Start duration (min)<input type="number" id="configSoft" min="1" max="120" value="${configDraft.softMinutes}"></label><label>Maximum SS → SOL (min)<input type="number" id="configMax" min="1" max="240" value="${configDraft.maxSsMinutes}"></label><label>Pre-watch start event<select id="preWatchStartEventId">${configDraft.preWatchStartEventId&&!configDraft.events.some(e=>e.enabled&&e.id===configDraft.preWatchStartEventId)?`<option selected value="${esc(configDraft.preWatchStartEventId)}">Deleted reference — review</option>`:''}<option value="">None</option>${configDraft.events.filter(e=>e.enabled&&e.anchor!=='Repeat').map(e=>`<option value="${esc(e.id)}" ${e.id===configDraft.preWatchStartEventId?'selected':''}>${esc(e.label)}</option>`).join('')}</select></label><label>MMO/PAM clearance event<select id="clearanceEventId">${configDraft.clearanceEventId&&!configDraft.events.some(e=>e.enabled&&e.id===configDraft.clearanceEventId)?`<option selected value="${esc(configDraft.clearanceEventId)}">Deleted reference — review</option>`:''}<option value="">None — minimum time only</option>${configDraft.events.filter(e=>e.enabled&&e.anchor!=='Repeat').map(e=>`<option value="${esc(e.id)}" ${e.id===configDraft.clearanceEventId?'selected':''}>${esc(e.label)}</option>`).join('')}</select></label><label>Prevent until cleared<select id="preventEventId">${configDraft.preventEventId&&!configDraft.events.some(e=>e.enabled&&e.id===configDraft.preventEventId)?`<option selected value="${esc(configDraft.preventEventId)}">Deleted reference — review</option>`:''}<option value="">No interlock</option>${configDraft.events.filter(e=>e.enabled&&e.anchor!=='Repeat').map(e=>`<option value="${esc(e.id)}" ${e.id===configDraft.preventEventId?'selected':''}>${esc(e.label)}</option>`).join('')}</select></label></div><p class="muted">The selected prevent event stays blocked until the minimum time has elapsed after the start event and the optional clearance event is confirmed. This is enforced by the server.</p><p class="muted">An actual SS Start anchors the SS events; later SOL edits do not move them.</p>`:`<label>Warning before next event (seconds)<input type="number" id="configWarning" min="0" max="3600" value="${configDraft.warningSeconds}"></label><p class="muted">Warning interval is stored in the profile. Audible alarms are not implemented in this test build.</p>`}</div><div class="config-actions"><button class="btn" id="saveProfile">💾 Save As New</button><button class="btn" id="exportProfile">Export JSON</button><label class="btn file-label">Import JSON<input type="file" id="importProfile" accept=".json,application/json" hidden></label><div class="config-footer-buttons"><button class="btn" id="applyConfig">Apply</button><button class="btn" id="closeConfig">Cancel</button></div></div><p id="configSaveStatus" role="status" aria-live="polite" class="muted"></p><p class="muted">Apply saves and verifies the selected profile. If the operation has not started, it also activates the profile; otherwise the running operation remains unchanged.</p>`;
const saveStatus=(message,error=false)=>{const el=d.querySelector('#configSaveStatus');if(el){el.textContent=message;el.style.color=error?'#ff7777':'#83e8a5';}};const on=(id,fn)=>{const e=d.querySelector('#'+id);if(e)e.onclick=fn};on('closeConfig',()=>{
  syncConfig();
  if(JSON.stringify(configDraft)!==configSavedSnapshot && !confirm('Discard unsaved configuration edits?'))return;
  document.getElementById('settingsModal').classList.remove('show');
});d.querySelector('#profileSelect').onchange=e=>{const next=e.target.value;syncConfig();if(JSON.stringify(configDraft)!==configSavedSnapshot && !confirm('Discard unsaved editor changes and switch configuration?')){e.target.value=chosenProfile;return;}chosenProfile=next;configDraft=next&&configProfiles[next]?structuredClone(configProfiles[next]):{...draftFromState(),useUtc:true};configSavedSnapshot=JSON.stringify(configDraft);paintConfig();};d.querySelectorAll('[data-tab]').forEach(b=>b.onclick=()=>{syncConfig();configTab=b.dataset.tab;paintConfig()});wireEventEditing(d,esc);d.querySelectorAll('[data-up]').forEach(b=>b.onclick=()=>{syncConfig();const i=+b.dataset.up;[configDraft.events[i-1],configDraft.events[i]]=[configDraft.events[i],configDraft.events[i-1]];paintConfig()});d.querySelectorAll('[data-remove]').forEach(b=>b.onclick=()=>{syncConfig();configDraft.events.splice(+b.dataset.remove,1);paintConfig()});on('sdcTest',()=>{if(!confirm('Replace editor draft with SDC Test?'))return;const first=clock(new Date(serverNow()+60000));configDraft={...draftFromState(),name:'SDC Test',useUtc:false,preWatchStartEventId:null,clearanceEventId:null,preventEventId:null,events:[{id:'sdc',label:'Move SDC',anchor:'Repeat',offsetMinutes:0,role:'All',enabled:true,repeatMinutes:1,firstTime:new Date(serverNow()+60000).toLocaleTimeString('en-GB',{timeZone:serverZone,hour:'2-digit',minute:'2-digit',hour12:false}),fromActual:false}]};chosenProfile='';paintConfig();});on('addSol',()=>{syncConfig();ensureSol();paintConfig();});on('addEvent',()=>{syncConfig();configDraft.events.push({id:'custom-'+(globalThis.crypto?.randomUUID?.()||Date.now().toString(36)+'-'+Math.random().toString(36).slice(2)),label:'New event',anchor:configDraft.events.some(e=>e.id==='sol'&&e.enabled)?'SOL':'Repeat',offsetMinutes:0,role:'All',enabled:true,repeatMinutes:1,firstTime:'00:00',fromActual:false});paintConfig()});on('applyProfile',async()=>{if(!chosenProfile)return alert('Select a saved profile');syncConfig();if(JSON.stringify(configDraft)!==configSavedSnapshot)return alert('You have unsaved edits. Save Changes before applying this configuration.');try{if(state.actual && Object.keys(state.actual).length>0){if(!confirm('This operation has recorded events.\n\nReset the current operation and apply "'+configProfiles[chosenProfile].name+'"?\n\nThis will permanently clear the current operation event timestamps and acknowledgements. Saved configurations will remain.\n\nPress Cancel to keep the operation unchanged.'))return;state=await profileFetch('/api/profiles/reset-and-apply/'+encodeURIComponent(chosenProfile),{method:'POST'});}else{state=await profileFetch('/api/profiles/apply/'+encodeURIComponent(chosenProfile),{method:'POST'});}document.getElementById('settingsModal').classList.remove('show');render();}catch(e){alert('Could not apply: '+e.message)}});on('deleteProfile',async()=>{if(!chosenProfile)return; if(!confirm('Delete selected saved configuration?'))return;try{await profileFetch('/api/profiles/'+encodeURIComponent(chosenProfile),{method:'DELETE'});delete configProfiles[chosenProfile];chosenProfile='';configDraft=draftFromState();configSavedSnapshot=JSON.stringify(configDraft);paintConfig()}catch(e){alert('Delete failed: '+e.message)}});on('exportProfile',()=>{syncConfig();const blob=new Blob([JSON.stringify(configDraft,null,2)],{type:'application/json'});const url=URL.createObjectURL(blob);const a=document.createElement('a');a.href=url;a.download='SeisTimer-'+configDraft.name.replace(/[^a-z0-9_-]+/gi,'_')+'.json';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000)});d.querySelector('#importProfile').onchange=async e=>{const file=e.target.files?.[0];if(!file)return;try{const obj=JSON.parse(await file.text());if(!Array.isArray(obj.events)||!obj.name)throw Error('Not a SeisTimer configuration');configDraft={...obj,id:''};chosenProfile='';configTab='events';paintConfig();alert('Imported into editor. Use Save As New to store it on the server.')}catch(e){alert('Import failed: '+e.message)}};
}

// Keep the DOM rows stable during editing. Reorder only after moving to another row.
function ensureSol(){const existing=configDraft.events.find(e=>e.id==='sol');if(existing){existing.enabled=true;existing.anchor='SOL';existing.offsetMinutes=0;}else configDraft.events.push({id:'sol',label:'SOL',anchor:'SOL',offsetMinutes:0,role:'All',enabled:true});}
function wireEventEditing(d,esc){
 const list=d.querySelector('.config-events');if(!list)return;
 let editing=null,dirty=false,pointer=false,pending=false,timer;
 const rowOf=el=>el?.closest?.('.config-event');
 function preview(){syncConfig();for(const row of list.children){const repeat=configDraft.events.find(e=>e.id===row.dataset.eventId)?.anchor==='Repeat';row.querySelector('.repeat-options').hidden=!repeat;row.classList.toggle('repeating-row',repeat);}dirty=true;const offsets=eventOffsets(configDraft.events);for(const row of list.children){row.querySelector('[data-preview]').textContent=previewOffset(offsets.get(row.dataset.eventId));}}
 function reorder(){
  if(!dirty||!list.isConnected)return;
  syncConfig();const offsets=sortConfigEvents();dirty=false;
  const rows=new Map([...list.children].map(r=>[r.dataset.eventId,r]));
  const active=rowOf(document.activeElement);const scroll=d.scrollTop,content=d.querySelector('.config-content'),inner=content?.scrollTop;
  // Move other rows around the focused row, never detach the focused control.
  const ordered=configDraft.events.map(e=>rows.get(e.id));
  if(active&&ordered.includes(active)){
   const i=ordered.indexOf(active);for(const r of ordered.slice(0,i))list.insertBefore(r,active);
   for(const r of ordered.slice(i+1))list.appendChild(r);
  }else for(const r of ordered)list.appendChild(r);
  configDraft.events.forEach((e,i)=>{const r=rows.get(e.id);r.querySelectorAll('[data-ev]').forEach(el=>el.dataset.ev=i);r.querySelector('[data-remove]').dataset.remove=i;r.querySelector('[data-preview]').textContent=previewOffset(offsets.get(e.id));const sel=r.querySelector('[data-key="anchor"]');const html=referenceOptions(e,i,esc);if(sel!==document.activeElement)sel.innerHTML=html;else sel.addEventListener('blur',()=>{if(sel.isConnected){const idx=Number(sel.dataset.ev);sel.innerHTML=referenceOptions(configDraft.events[idx],idx,esc);}},{once:true});});
  d.scrollTop=scroll;if(content)content.scrollTop=inner;
 }
 function schedule(){clearTimeout(timer);timer=setTimeout(()=>{if(!pointer&&pending){pending=false;reorder();}},0);}
 function selectRow(row){if(!row)return;if(editing&&editing!==row&&dirty){pending=true;schedule();}editing=row;}
 list.addEventListener('input',e=>{if(e.target.matches('[data-ev]'))preview();});
 list.addEventListener('change',e=>{if(e.target.matches('[data-ev]')){preview();if(e.target.dataset.key==='anchor'&&e.target.value==='SOL'&&!configDraft.events.some(x=>x.id==='sol'&&x.enabled)){ensureSol();paintConfig();}}});
 list.addEventListener('pointerdown',e=>{pointer=true;selectRow(rowOf(e.target));});
 list.addEventListener('focusin',e=>selectRow(rowOf(e.target)));
 list.addEventListener('click',()=>{pointer=false;schedule();});
 list.addEventListener('pointerup',()=>{pointer=false;schedule();});
 list.addEventListener('pointercancel',()=>{pointer=false;schedule();});
}

// Persistent save handler: attached once, independent of Settings tab repaints.
(function installProfileSave(){
 if(window.__profileSaveWired)return;
 window.__profileSaveWired=true;
 let saving=false;
 document.addEventListener('click',async ev=>{
  const button=ev.target.closest?.('#saveProfile,#applyConfig');
  if(!button||!document.getElementById('settingsModal')?.contains(button))return;
  ev.preventDefault();ev.stopImmediatePropagation();
  if(saving||button.disabled)return;
  const updating=button.id==='applyConfig' && !!(chosenProfile&&configProfiles[chosenProfile]);
  const status=(msg,bad=false)=>{const e=document.getElementById('configSaveStatus');if(e){e.textContent=msg;e.style.color=bad?'#ff7777':'#83e8a5';}};
  try{
   syncConfig();
   const keys=['preWatchStartEventId','clearanceEventId','preventEventId'];
   const valid=id=>!id||configDraft.events.some(e=>e.id===id&&e.enabled&&e.anchor!=='Repeat');
   const clearanceConfigured=configDraft.events.some(e=>e.enabled&&/MMO|PAM/i.test(e.label)&&/clearance|confirm|clarify/i.test(e.label));
   const invalid=keys.some(k=>!valid(configDraft[k])) || (configDraft.preventEventId&&(!configDraft.preWatchStartEventId||configDraft.preventEventId===configDraft.preWatchStartEventId||configDraft.preventEventId===configDraft.clearanceEventId)) || (clearanceConfigured&&!configDraft.clearanceEventId);
   if(invalid){
     if(!confirm('Timing references are incomplete. Save with event blocking DISABLED? Review Timing before using this profile for seismic operations.'))return;
     keys.forEach(k=>{if(!valid(configDraft[k]))configDraft[k]=null;});
     configDraft.preventEventId=null;
   }
   sortConfigEvents();
   paintConfig();
   saving=true;
   const buttons=[...document.querySelectorAll('#saveProfile,#applyConfig')];
   buttons.forEach(b=>b.disabled=true);
   status('Saving configuration…');
   const saved=await profileFetch('/api/profiles/save',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({...configDraft,id:updating?chosenProfile:''})});
   if(!saved?.id)throw Error('Server did not return a saved profile ID.');
   // Read back from disk-backed server state before claiming success.
   let verified;
   try{
    const latest=await profileFetch('/api/profiles');
    verified=latest?.[saved.id];
    if(!verified || JSON.stringify(verified)!==JSON.stringify(saved))throw Error('Saved profile verification mismatch.');
   }catch(err){
    // The write may have succeeded; do not retry automatically or risk duplicate profiles.
    configProfiles[saved.id]=saved;chosenProfile=saved.id;configDraft=structuredClone(saved);
    configSavedSnapshot=JSON.stringify(configDraft);paintConfig();
    status('Save was accepted, but verification failed. Reopen Settings to confirm before saving again: '+err.message,true);
    return;
   }
   configProfiles[saved.id]=verified;chosenProfile=saved.id;configDraft=structuredClone(verified);
   configSavedSnapshot=JSON.stringify(configDraft);paintConfig();
   if(button.id==='applyConfig'){
     const running=!!(state?.sol||state?.preStart||state?.ssStart||Object.keys(state?.actual||{}).length);
     if(running){
       document.getElementById('settingsModal').classList.remove('show');
     }else{
       try{
         state=await profileFetch('/api/profiles/apply/'+encodeURIComponent(verified.id),{method:'POST'});
         document.getElementById('settingsModal').classList.remove('show');
         render();
       }catch(e){status('✓ Saved, but could not activate configuration: '+e.message,true);}
     }
   }else status('✓ Configuration "'+verified.name+'" saved and verified.');
  }catch(err){
   if(String(err.message).includes('Timing:')){configTab='timing';paintConfig();}
   status('Configuration NOT saved: '+(err?.message||String(err)),true);
  }finally{
   saving=false;
   document.querySelectorAll('#saveProfile,#applyConfig').forEach(b=>b.disabled=false);
  }
 },true);
})();
