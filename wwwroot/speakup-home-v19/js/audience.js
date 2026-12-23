/* The same continuous strip warp on local files or hosted pages.
   Uses no WebGL textures, and never reads pixels back from the image. */
window.SpeakUpBodyMotion = function(originalCanvas) {
  let canvas=originalCanvas;
  let ctx=canvas.getContext('2d');
  if(!ctx){
    canvas=originalCanvas.cloneNode();
    originalCanvas.replaceWith(canvas);
    ctx=canvas.getContext('2d');
  }
  if(!ctx)return null;
  canvas.dataset.renderer='canvas2d';
  const clamp=v=>Math.max(0,Math.min(1,v));
  const ease=(v,a,b)=>{const f=clamp((v-a)/(b-a));return f*f*(3-2*f);};
  const peak=(v,c,r)=>Math.exp(-Math.pow((v-c)/r,2));
  return {prepare(){},draw(img,{bend=0,extend=0,tuck=0,sway=0,follow=0}={}) {
    const w=canvas.width,h=canvas.height, rows=144;
    ctx.clearRect(0,0,w,h);
    const dy=(u,side)=>bend*((1-ease(u,.62,.95))*19+peak(u,.765,.09)*5)-extend*(1-ease(u,.60,.94))*5.5
      -tuck*(ease(u,.54,.70)*10+ease(u,.82,.959)*6)
      +side*follow*peak(u,.42,.14)*2;
    for(let i=0;i<rows;i++){
      const t=i/rows,n=(i+1)/rows;
      const m=(t+n)/2,torso=1-ease(m,.62,.951);
      const shift=sway*torso;
      const d=peak(m,.765,.09)*(bend*7-tuck*5.5)+peak(m,.44,.13)*follow*2+peak(m,.57,.22)*bend*1.5;
      const sx=img.naturalWidth/2;
      for(const side of [-1,1]){
        const y=Math.round(t*h+dy(t,side));
        const yEnd=Math.round(n*h+dy(n,side));
        if(yEnd<=y)continue;
        const dx=w/2+shift, half=w/2+d;
        ctx.drawImage(img,side<0?0:sx,t*img.naturalHeight,sx,(n-t)*img.naturalHeight,
          side<0?dx-half:dx,y,half,yEnd-y);
      }
    }
    return true;
  }};
};

(() => {
  const hub = document.querySelector('.sf-audience.role-motion');
  if (!hub) return;
  const figure = hub.querySelector('.role-actor');
  const base = figure.querySelector('.actor-main');
  const overlay = figure.querySelector('.actor-next');
  const canvas = figure.querySelector('.actor-body');
  let mesh=null;
  try { mesh=window.SpeakUpBodyMotion?.(canvas)||null; } catch {}
  const label = figure.querySelector('.actor-label');
  const number = figure.querySelector('.actor-index');
  const tabs = [...hub.querySelectorAll('[role="tab"]')];
  const panels = tabs.map(t => document.getElementById(t.getAttribute('aria-controls')));
  const deck = hub.querySelector('.sf-deck');
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const keys = ['candidate','employer','expert'];
  const labels = ['Job seeker','Hiring manager','Expert coach'];
  const poses = ['front','gesture'];
  const walkAssets = ['walk','walk_b','walk_c','walk_d'];
  const cache = new Map();
  const path = key => hub.dataset.actorAssets + key + '.webp';
  function warm(key) {
    const image = new Image();
    return new Promise(resolve => {
      image.onload = () => {cache.set(key,image);resolve(true);};
      image.onerror = () => resolve(false);
      image.src = path(key);
    });
  }
  if (!reduced.matches) figure.classList.add('is-waiting');
  const HOP_MS = 710;
  const ready = Promise.race([Promise.allSettled([...keys.flatMap(role=>poses.map(p=>role+'-'+p)),...walkAssets,'candidate-side'].map(warm)),new Promise(done=>setTimeout(done,520))]);
  let current=0, target=0, run=0, frame=0, hasEntered=false, moving=false;
  function show(img,asset,flip=1,scale=1,lift=0, force=false) {
    if (!force && !cache.has(asset) && asset!=='candidate-front') return;
    if (img.dataset.asset!==asset) {img.src=path(asset);img.dataset.asset=asset;}
    img.style.setProperty('--flip',flip);
    img.style.setProperty('--squash',scale);
    img.style.setProperty('--lift',lift+'px');
  }
  const cast = (i,pose) => keys[i]+'-'+pose;
  const clamp = (t) => Math.min(1,Math.max(0,t));
  const smooth = (t) => {t=clamp(t);return t*t*(3-2*t);};
  function paint(a,b,mix=0,dx=0,dy=0) {
    show(base,...a,dy);
    if (b) show(overlay,...b,dy);
    overlay.style.opacity=b?mix:0;
    figure.style.setProperty('--walk-x',dx+'px');
    figure.classList.remove('is-waiting');
  }
  function decorate(i) {
    figure.dataset.role=keys[i];
    label.textContent=labels[i];
    number.textContent='0'+(i+1);
  }
  function jumpTransform(y=0,compression=1,flight=0) {
    figure.style.setProperty('--jump-y',y+'px');
    figure.style.setProperty('--jump-stretch',compression);
    figure.style.setProperty('--shadow-wide',1+flight*.19);
    figure.style.setProperty('--shadow-opacity',1-flight*.42);
  }
  function snap(i,pose='gesture') {
    jumpTransform();
    figure.classList.remove('is-articulating');
    show(base,cast(i,pose),1,1,0,true);
    overlay.style.opacity=0;
    figure.style.setProperty('--walk-x','0px');
    figure.classList.remove('is-waiting');
    figure.dataset.motion='idle';
    current=i;
    moving=false;
    decorate(i);
  }
  function timeline(stamp,duration,fn,finish) {
    cancelAnimationFrame(frame);
    let start;
    const tick=(now)=>{
      if(stamp!==run) return;
      start??=now;
      const t=clamp((now-start)/duration);
      try {fn(t);} catch {
        if (stamp===run) snap(target);
        return;
      }
      if(t<1) frame=requestAnimationFrame(tick);
      else finish();
    };
    frame=requestAnimationFrame(tick);
  }
  function sequence(list,t,feather=.045) {
    let j=list.findIndex((v,index)=>t<v[0] && index>0);
    if (j<0) j=list.length-1;
    const prior=list[j-1];
    const next=list[j];
    return [prior.slice(1),next.slice(1),smooth((t-next[0]+feather)/feather)];
  }
  function react(stamp,i) {
    if (reduced.matches) {snap(i);return;}
    const front=cast(i,'front'), gesture=cast(i,'gesture');
    if (!cache.has(front)||!cache.has(gesture)) {snap(i);return;}
    timeline(stamp,[230,190,260][i],t=>paint([front,1,1],[gesture,1,1],smooth(t)),()=>snap(i));
  }
  async function hop(i) {
    const previous=current;
    const stamp=++run;
    moving=true;
    await ready;
    if (stamp!==run) return;
    if (reduced.matches) {snap(i);return;}
    const before=cast(previous,'gesture'), after=cast(i,'gesture');
    const backup=setTimeout(()=> {
      if(stamp===run && moving){
        ++run;
        cancelAnimationFrame(frame);
        snap(i);
      }
    },1000);
    if (!cache.has(before)||!cache.has(after)) {clearTimeout(backup);snap(i);return;}
    // Both outfits follow the same continuous body path. Only the texture
    // switches, once, at the apex. There is no whole-body opacity blend.
    if(mesh) {
      try{mesh.prepare(cache.get(before));mesh.prepare(cache.get(after));}catch{}
    }
    figure.dataset.motion='prepare';
    const height=Math.max(24,Math.min(50,figure.clientHeight*.082));
    timeline(stamp,HOP_MS,t=>{
      const air=clamp((t-.22)/.54);
      const flight=4*air*(1-air);
      const crouch=t<.22 ? smooth(t/.145)*(1-smooth((t-.145)/.075)) : 0;
      const hit=t>.76 ? smooth((t-.76)/.071)*(1-smooth((t-.831)/.169)) : 0;
      const push=Math.max(0,1-Math.abs((t-.232)/.05));
      const settle=t>.76 ? Math.sin((t-.76)*28)*Math.exp(-(t-.76)*10)*(1-t)/.24 : 0;
      const selected=t<.49?previous:i;
      const source=t<.49?before:after;
      jumpTransform(-height*flight,1,flight);
      decorate(selected);
      figure.dataset.motion=t<.22?'crouch':t<.76?'flight':'landing';
      let onMesh=false;
      try{onMesh=mesh?.draw(cache.get(source),{bend:crouch*.92+hit*.88,extend:push*.75,tuck:flight*.80,sway:Math.sin(t*Math.PI*2)*2.5,follow:Math.sin(t*Math.PI*2)*flight*.6-settle*.92});}catch {mesh=null;}
      base.dataset.visibleRole=keys[selected];
      figure.classList.toggle('is-articulating',Boolean(onMesh));
      if(!onMesh){
        paint([source,1,1]);
        jumpTransform(-height*flight,1-.032*(crouch+hit),flight);
      }
    },()=>{clearTimeout(backup);snap(i);});
  }
  function choose(i,focus=false) {
    if (!tabs[i]) return;
    if (focus) tabs[i].focus({preventScroll:true});
    if (target===i) return;
    target=i;
    tabs.forEach((tab,j)=>{
      tab.setAttribute('aria-selected',String(i===j));
      tab.tabIndex=i===j?0:-1;
      panels[j].hidden=i!==j;
      panels[j].classList.remove('sf-enter');
    });
    void panels[i].offsetWidth;
    panels[i].classList.add('sf-enter');
    if(moving){
      // Rapid selection starts from the outfit currently facing the user.
      const visible=keys.indexOf(figure.dataset.role);
      snap(visible<0?current:visible);
    }
    hop(i);
  }
  tabs.forEach((tab,i)=>{
    tab.addEventListener('click',()=>choose(i));
    tab.addEventListener('keydown',e=>{
      const index=({ArrowRight:(i+1)%3,ArrowLeft:(i+2)%3,ArrowDown:(i+1)%3,ArrowUp:(i+2)%3,Home:0,End:2})[e.key];
      if (index===undefined) return;
      e.preventDefault();
      choose(index,true);
    });
  });
  const roleHashes=['#for','#for-employers','#for-experts'];
  // Keep all three deep links anchored to the stage edge, not an inner tab.
  for(const i of [1,2]){
    const id=tabs[i].id;
    tabs[i].id=i===1?'sf-tab-hiring':'sf-tab-coaching';
    panels[i].setAttribute('aria-labelledby',tabs[i].id);
    const anchor=document.createElement('span');
    anchor.id=id;
    anchor.className='audience-fragment';
    anchor.setAttribute('aria-hidden','true');
    hub.prepend(anchor);
  }

  const header=document.querySelector('.site-header');
  const syncHeader=()=>{
    const height=header?.offsetHeight||0;
    hub.style.setProperty('--audience-nav-height',height+'px');
    const bounds=hub.getBoundingClientRect();
    header?.classList.toggle('over-role-audience',height>0 && bounds.top<=height+1 && bounds.bottom>height+1);
  };
  let headerFrame=0;
  const queueHeader=()=>{
    if(headerFrame)return;
    headerFrame=requestAnimationFrame(()=>{headerFrame=0;syncHeader();});
  };
  syncHeader();
  window.addEventListener('scroll',queueHeader,{passive:true});
  window.addEventListener('resize',queueHeader,{passive:true});
  if(header && typeof ResizeObserver==='function')new ResizeObserver(queueHeader).observe(header);
  const fitSection=(instant=false)=>{
    const y=Math.max(0,Math.round(window.scrollY+hub.getBoundingClientRect().top));
    window.scrollTo({top:y,behavior:instant||reduced.matches?'instant':'smooth'});
    queueHeader();
  };
  const onHash = () => {
    const index=roleHashes.indexOf(location.hash);
    if(index>=0){choose(index);fitSection(true);}
  };
  window.addEventListener('hashchange',onHash);
  reduced.addEventListener?.('change',()=>{++run;cancelAnimationFrame(frame);snap(target);});
  async function enter(){
    if(hasEntered) return;
    hasEntered=true;
    const stamp=run;
    await ready;
    if (run!==stamp) return;
    if (target!==0 || reduced.matches || !walkAssets.every(a=>cache.has(a))) {snap(target);return;}
    moving=true;
    const inbound=[
      [0,'walk',1,1],[.095,'walk_b',1,1],[.19,'walk_c',1,1],[.28,'walk_d',1,1],
      [.37,'walk',1,1],[.46,'walk_b',1,1],[.55,'walk_c',1,1],[.64,'walk_d',1,1],
      [.73,'walk',1,1],[.84,'candidate-side',1,1],[.96,'candidate-front',1,1],[1,'candidate-front',1,1]
    ];
    const bounds=figure.getBoundingClientRect();
    const right=hub.getBoundingClientRect().right;
    const distance=Math.ceil(right-(bounds.left+bounds.width/2)+Math.min(130,bounds.width*.37));
    timeline(stamp,Math.max(1080,Math.min(1560,distance*3.15)),t=>{
      const travel=t<.68 ? .82*t/.68 : .82+.18*smooth((t-.68)/.27);
      paint(...sequence(inbound,t,.043),distance*(1-travel),t<.83?-2*Math.abs(Math.sin(t*Math.PI*10)):0);
    },()=>react(stamp,0));
  }
  document.addEventListener('click',event=>{
    const anchor=event.target.closest?.('a[href^="#for"]');
    if(!anchor)return;
    const i=roleHashes.indexOf(anchor.hash);
    if(i<0 || event.defaultPrevented || event.button!==0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)return;
    event.preventDefault();
    if(location.hash!==anchor.hash)history.pushState(null,'',anchor.hash);
    choose(i);
    fitSection();
  });
  if(roleHashes.includes(location.hash)){
    const initial=location.hash;
    requestAnimationFrame(()=>requestAnimationFrame(()=>{if(location.hash===initial)onHash();}));
    if(document.readyState!=='complete')window.addEventListener('load',()=>{if(location.hash===initial)onHash();},{once:true});
  }
  if('IntersectionObserver' in window){
    const io=new IntersectionObserver(([e])=>{if(e.isIntersecting){io.disconnect();enter();}},{threshold:.24});
    io.observe(hub);
  } else enter();
})();
