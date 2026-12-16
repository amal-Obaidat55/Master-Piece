(() => {
  // Keep the styles active if the development server still has the previous Razor view loaded.
  if (document.querySelector('#hero.studio-hero')) document.body.classList.add('signal-home');
  document.querySelector('#hero')?.classList.add('is-ready');
  const how = document.querySelector('#how');
  const siteHeader = document.querySelector('.site-header');
  const pageProgress = document.querySelector('.scrollProgress i');
  if (!how) return;
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const tall = matchMedia('(min-height: 500px)');
  const steps = [...how.querySelectorAll('.how__step')];
  const buttons = steps.map(step => step.querySelector('button'));
  const panes = [...how.querySelectorAll('[data-pane]')];
  const bars = [...how.querySelectorAll('.how__progress i')];
  const counter = how.querySelector('#screen-step-counter');
  const percent = how.querySelector('#process-percent');
  const pause = how.querySelector('.process-pause');
  const laptop = how.querySelector('.signal-laptop');
  const display = how.querySelector('.signal-laptop__screen');
  const shared = Boolean(how.closest('.desk-stage'));
  const pinned = () => !shared && tall.matches && !reduced.matches;
  const clamp = n => Math.min(1, Math.max(0,n));
  const start = .13, end = .87;
  const smooth = (p,a,b) => { const t = clamp((p-a)/(b-a)); return t*t*(3-2*t); };
  let active = -1, frame = 0, animation, inView = false, manualPause = false;
  const paint = p => {
    bars.forEach((bar,i) => bar.style.transform = `scaleX(${clamp(p*bars.length-i).toFixed(4)})`);
    percent.textContent = Math.round(p*100)+'%';
  };
  function select(i) {
    if (i===active) return;
    active=i;
    counter.textContent=String(i+1).padStart(2,'0')+' / '+String(steps.length).padStart(2,'0');
    steps.forEach((step,k) => {
      step.classList.toggle('is-active',k===i);
      step.classList.toggle('is-done',k<i);
      buttons[k].setAttribute('aria-pressed',String(k===i));
      panes[k].classList.toggle('is-active',k===i);
      panes[k].hidden=k!==i;
    });
    animation?.cancel();
    if (!reduced.matches && !manualPause) animation=panes[i].animate(
      [{opacity:0, transform:'translateY(5px)'},{opacity:1,transform:'none'}],
      {duration:190,easing:'cubic-bezier(.2,.7,.3,1)'});
  }
  function motion() {
    how.classList.toggle('is-looping',inView && !manualPause && !reduced.matches && !document.hidden && !display.inert);
  }
  function readScroll() {
    frame=0;
    const max=document.documentElement.scrollHeight-innerHeight;
    if (pageProgress) pageProgress.style.transform=`scaleX(${max>0?clamp(scrollY/max):0})`;
    siteHeader?.classList.toggle('is-solid',scrollY>30);
    if (!pinned()) return;
    const rect=how.getBoundingClientRect();
    const p=clamp(-rect.top/Math.max(1,rect.height-innerHeight));
    const hinge=smooth(p,.012,.13)*(1-smooth(p,.888,.987));
    const light=smooth(p,.088,.132)*(1-smooth(p,.879,.925));
    laptop.style.setProperty('--closed-lift',`${-24*(1-smooth(hinge,0,.65))}px`);
    laptop.style.setProperty('--hinge-angle',`${-86*(1-hinge)}deg`);
    laptop.style.setProperty('--lid-front',1-smooth(hinge,.02,.25));
    laptop.style.setProperty('--screen-light',light);
    if (light<.15 && display.contains(document.activeElement)) how.querySelector('.how__title').focus({preventScroll:true});
    display.inert=light<.15;
    const flow=clamp((p-start)/(end-start));
    select(Math.min(steps.length-1,Math.floor(flow*steps.length)));
    paint(flow);
    motion();
  }
  const request=() => { if (!frame) frame=requestAnimationFrame(readScroll); };
  function choose(i) {
    if (shared && window.speakupDesk?.navigate(i)) return;
    if (!pinned()) { select(i); paint((i+.5)/steps.length); return; }
    const rect=how.getBoundingClientRect();
    const target=start+(end-start)*(i+.33)/steps.length;
    scrollTo({top:scrollY+rect.top+(rect.height-innerHeight)*target,behavior:'smooth'});
  }
  buttons.forEach((b,i) => {
    b.addEventListener('click',()=>choose(i));
    b.addEventListener('keydown', e => {
      const count=steps.length;
      const n=['ArrowRight','ArrowDown'].includes(e.key)?(i+1)%count:
              ['ArrowLeft','ArrowUp'].includes(e.key)?(i+count-1)%count:
              e.key==='Home'?0:e.key==='End'?count-1:-1;
      if(n<0) return;
      e.preventDefault(); buttons[n].focus({preventScroll:true}); choose(n);
    });
  });
  pause.addEventListener('click',()=>{
    manualPause=!manualPause;
    pause.setAttribute('aria-pressed',String(manualPause));
    pause.setAttribute('aria-label',manualPause?'Resume sample animations':'Pause sample animations');
    if (manualPause) animation?.cancel();
    motion();
  });
  function sync() {
    how.style.setProperty('--demo-nav-height',(siteHeader?.offsetHeight??60)+'px');
    how.classList.toggle('is-pinned',pinned());
    pause.hidden=reduced.matches;
    if (reduced.matches) animation?.cancel();
    if (!pinned() && (!shared || how.closest(".desk-sequence")?.dataset.deskPin==="false")) { display.inert=false; paint((active+.5)/steps.length); }
    request(); motion();
  }
  if ('IntersectionObserver' in window) {
    new IntersectionObserver(([entry])=>{inView=entry.isIntersecting;motion();},{threshold:0.35}).observe(laptop);
  } else { inView=true; }
  how.addEventListener('speakup:flow',e=>{
    const flow=e.detail;
    select(Math.min(steps.length-1, Math.floor(flow*steps.length)));
    paint(flow); motion();
  });
  select(0); sync();
  window.addEventListener('scroll',request,{passive:true});
  window.addEventListener('resize',sync,{passive:true});
  window.addEventListener('focusout',request);
  document.addEventListener('visibilitychange',motion);
  tall.addEventListener('change',sync);
  reduced.addEventListener('change',sync);
})();
