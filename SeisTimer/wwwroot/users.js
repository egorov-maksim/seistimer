// User management and activity log (admin only; the server enforces this too).
const $=id=>document.getElementById(id);
const esc=x=>String(x??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const roles=[['admin','Admin — operator + users'],['main','Main — operator'],['ecr','ECR — read-only'],['gunners','Gunners — read-only']];
let me=null;
async function api(url,options={}){
  const r=await fetch(url,{cache:'no-store',...options,headers:options.body?{'Content-Type':'application/json'}:{}});
  if(r.status===401){location.href='/login?returnUrl=/users.html';throw Error('Signed out');}
  const text=await r.text();
  if(!r.ok)throw Error(text.replace(/^"|"$/g,'')||('HTTP '+r.status));
  return text?JSON.parse(text):null;
}
const when=d=>d?new Date(d).toLocaleString(undefined,{dateStyle:'short',timeStyle:'medium'}):'never';
function status(message,bad=false){const s=$('status');s.textContent=message;s.style.color=bad?'#ff9a8a':'#83e8a5';}
async function loadUsers(){
  const list=await api('/api/users');
  $('userRows').innerHTML=list.map(u=>{const self=u.username===me?.username;return `<tr data-id="${u.id}" data-name="${esc(u.username)}">
    <td><b>${esc(u.username)}</b>${self?' <span class="muted">(you)</span>':''}${u.displayName?`<div class="muted">${esc(u.displayName)}</div>`:''}</td>
    <td><select data-role aria-label="Role for ${esc(u.username)}" ${self?'disabled title="You cannot change your own role"':''}>${roles.map(([v,l])=>`<option value="${v}" ${u.role===v?'selected':''}>${esc(l)}</option>`).join('')}</select></td>
    <td>${u.disabled?'<span class="tag-disabled">Disabled</span>':'Active'}</td>
    <td>${when(u.lastLoginAt)}</td>
    <td><div class="user-actions"><button class="btn" data-pw>Set password</button>${self?'':`<button class="btn" data-toggle="${u.disabled?'enable':'disable'}">${u.disabled?'Enable':'Disable'}</button><button class="btn danger" data-del>Delete</button>`}</div></td></tr>`;}).join('');
}
async function loadAudit(){
  const list=await api('/api/audit?limit=300');
  $('auditRows').innerHTML=list.map(a=>`<tr><td>${when(a.at)}</td><td>${esc(a.username||'—')}</td><td>${esc(a.action)}</td><td>${esc(a.detail||'')}</td></tr>`).join('')||'<tr><td colspan="4" class="muted">No activity yet.</td></tr>';
}
async function run(action,done){try{await action();status(done);await Promise.all([loadUsers(),loadAudit()]);}catch(e){status(e.message,true);}}
$('newRole').innerHTML=roles.map(([v,l])=>`<option value="${v}" ${v==='main'?'selected':''}>${esc(l)}</option>`).join('');
$('addForm').onsubmit=e=>{
  e.preventDefault();const f=e.target;
  if(f.password.value.length<8){status('Password must be at least 8 characters.',true);return;}
  run(async()=>{await api('/api/users',{method:'POST',body:JSON.stringify({username:f.username.value.trim(),displayName:f.displayName.value.trim(),role:f.role.value,password:f.password.value})});f.reset();$('newRole').value='main';},'User '+f.username.value.trim()+' added.');
};
$('userRows').addEventListener('change',e=>{
  if(!e.target.matches('[data-role]'))return;const row=e.target.closest('tr');
  run(()=>api(`/api/users/${row.dataset.id}/role`,{method:'POST',body:JSON.stringify({role:e.target.value})}),'Role changed for '+row.dataset.name+'.').then(loadUsers);
});
$('userRows').addEventListener('click',e=>{
  const b=e.target.closest('button');if(!b)return;const row=b.closest('tr'),id=row.dataset.id,name=row.dataset.name;
  if(b.matches('[data-pw]')){const pw=prompt('New password for '+name+' (min. 8 characters):');if(pw===null)return;if(pw.length<8){status('Password must be at least 8 characters.',true);return;}run(()=>api(`/api/users/${id}/password`,{method:'POST',body:JSON.stringify({password:pw})}),'Password set for '+name+'.');}
  else if(b.dataset.toggle){const disable=b.dataset.toggle==='disable';if(disable&&!confirm('Disable '+name+'? They are signed out and cannot sign in until enabled.'))return;run(()=>api(`/api/users/${id}/disabled`,{method:'POST',body:JSON.stringify({disabled:disable})}),name+(disable?' disabled.':' enabled.'));}
  else if(b.matches('[data-del]')){if(!confirm('Delete '+name+'? This cannot be undone. Their past activity stays in the log.'))return;run(()=>api(`/api/users/${id}`,{method:'DELETE'}),name+' deleted.');}
});
$('refreshAudit').onclick=()=>loadAudit().catch(e=>status(e.message,true));
$('signOut').onclick=async()=>{try{await fetch('/api/logout',{method:'POST'});}finally{location.href='/login';}};
(async()=>{try{me=await api('/api/me');await Promise.all([loadUsers(),loadAudit()]);}catch(e){status(e.message,true);}})();
