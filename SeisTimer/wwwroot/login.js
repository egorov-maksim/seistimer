// Sign-in page. Only same-site return paths are followed after sign-in.
const form=document.getElementById('loginForm'),err=document.getElementById('error'),btn=document.getElementById('submit');
function target(home){const r=new URLSearchParams(location.search).get('returnUrl');return r&&r.startsWith('/')&&!r.startsWith('//')&&!r.startsWith('/\\')&&!r.startsWith('/login')?r:home;}
form.onsubmit=async e=>{
  e.preventDefault();err.textContent='';
  if(!form.username.value.trim()||!form.password.value){err.textContent='Enter your username and password.';return;}
  btn.disabled=true;
  try{
    const r=await fetch('/api/login',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({username:form.username.value.trim(),password:form.password.value})});
    if(r.status===429){err.textContent='Too many attempts. Wait a few minutes and try again.';return;}
    const x=await r.json().catch(()=>({}));
    if(!r.ok){err.textContent=x.error||'Sign-in failed.';form.password.select();return;}
    location.replace(target(x.home||'/'));
  }catch{err.textContent='Cannot reach the server.';}
  finally{btn.disabled=false;}
};
