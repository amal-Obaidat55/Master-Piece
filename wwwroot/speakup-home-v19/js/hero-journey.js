(() => {
  const actorSpriteRoot = new URL('../images/actor-', document.currentScript.src).href;
  const intro=document.querySelector('.studio-intro'), stage=intro?.querySelector('.studio-stage');
  const lane=stage?.querySelector('.hero-walk'), actor=lane?.querySelector('.hero-walker');
  const title=stage?.querySelector('.heroTitle'), control=stage?.querySelector('#power-motion');
  const greeting=stage?.querySelector('.wave-greeting');
  if (!actor || !title) return;
  const motion=matchMedia('(min-height:500px) and (prefers-reduced-motion:no-preference)');
  const frames=['walk-a','walk-b','walk-c','walk-d','think'];
  const poses=frames.map((key,i)=>{
    const img=i===4?actor.firstElementChild:new Image();
    if(i!==4){img.src=actorSpriteRoot+key+'.webp';img.alt='';actor.append(img);}
    img.style.opacity=i===4?'1':'0';
    return img;
  });
  const clamp=x=>Math.max(0,Math.min(1,x));
  const smooth=(x,a,b)=>{const t=clamp((x-a)/(b-a));return t*t*(3-2*t);};
  let raf=0,p=0;
  function draw(t) {
    const incoming=clamp(t/.28), outgoing=smooth(t,.46,.978);
    const stop=innerWidth<630?.205:.18;
    const x=-.12+(stop+.12)*incoming+(1.135-stop)*outgoing;
    const walking=t<.28 || t>.46;
    const thinking=t>=.264 && t<=.48;
    const stride=(x+.12)*innerWidth/Math.max(42,actor.offsetHeight*.36);
    const phase=stride*4;
    const gait=Math.round(phase)%4;
    const breath=.65*Math.sin(t*85);
    lane.dataset.state=t>=.98?'out':walking?'walk':'think';
    greeting?.classList.toggle('is-waving',t<.008 && !document.hidden);
    greeting?.style.setProperty('--wave-greeting',1-smooth(t,.005,.065));
    poses.forEach((img,i)=>img.style.opacity=String(i===(thinking?4:gait)?1:0));
    lane.style.setProperty('--hero-actor-x',x*100+'%');
    lane.style.setProperty('--walk-bob',(walking?-1.65*Math.sin(stride*Math.PI*2)**2:breath)+'px');
    lane.style.setProperty('--walk-presence',String(smooth(x,-.10,.04)*(1-smooth(x,1.01,1.11))));
    lane.style.setProperty('--thought-x',(x+.045)*100+'%');
    const bubble=smooth(t,.275,.315)*(1-smooth(t,.416,.47));
    lane.style.setProperty('--thought-alpha',bubble);
    lane.style.setProperty('--thought-rise',(1-bubble)*6+'px');
    const rel=innerWidth*x-title.getBoundingClientRect().left;
    title.classList.toggle('title-shadow',t>0 && t<.975);
    title.style.setProperty('--ink-x',(rel-actor.offsetHeight*.055)+'px');
    title.style.setProperty('--ink-width',Math.max(24,actor.offsetHeight*.12)+'px');
  }
  function render() {
    raf=0;
    if(!motion.matches){lane.dataset.state='out';title.classList.remove('title-shadow');return;}
    if(control?.getAttribute('aria-pressed')==='false'){greeting?.classList.remove('is-waving');return;}
    const travel=Math.max(1,intro.offsetHeight-stage.offsetHeight);
    const target=clamp(-intro.getBoundingClientRect().top/travel);
    p=target===1||Math.abs(p-target)<.002?target:p+(target-p)*.33;
    draw(p);
    if(p!==target)queue();
  }
  function queue(){if(!raf)raf=requestAnimationFrame(render);}
  function sync(){intro.dataset.walkPin=String(motion.matches);queue();}
  motion.addEventListener('change',sync);
  window.addEventListener('scroll',queue,{passive:true});
  window.addEventListener('resize',sync,{passive:true});
  document.addEventListener('visibilitychange',queue);
  control?.addEventListener('click',queue);
  sync();
})();
