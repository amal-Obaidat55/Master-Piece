(() => {
  const hero = document.getElementById('hero');
  const control = document.getElementById('power-motion');
  const header = document.querySelector('.site-header');
  const simulation = document.getElementById('simulation');
  if (!hero || !control) return;
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  let paused=false, frame=0;
  function render() {
    frame=0;
    const box=hero.getBoundingClientRect();
    const headerHeight=header?.offsetHeight ?? 0;
    header?.classList.toggle('over-studio-hero',box.bottom>headerHeight+4);
    const pane=simulation?.getBoundingClientRect();
    header?.classList.toggle('over-simulation',Boolean(pane && pane.top<=headerHeight*.60 && pane.bottom>headerHeight));
    hero.dataset.onscreen=String(box.bottom>0 && box.top<innerHeight && !document.hidden);
  }
  function queue(){if(!frame)frame=requestAnimationFrame(render);}
  function sync() {
    hero.dataset.motionEnabled=String(!reduced.matches);
    hero.dataset.motionPaused=String(paused);
    control.hidden=reduced.matches;
    control.setAttribute('aria-pressed',String(!paused));
    control.title=paused?'Play hero motion':'Pause hero motion';
    queue();
  }
  control.addEventListener('click',()=>{ paused=!paused; sync(); });
  reduced.addEventListener('change',sync);
  document.addEventListener('visibilitychange',queue);
  window.addEventListener('scroll',queue,{passive:true});
  window.addEventListener('resize',queue,{passive:true});
  sync();
})();
