(() => {
  const hub = document.querySelector('.sf-audience');
  if (!hub) return;
  const tabs = [...hub.querySelectorAll('[role="tab"]')];
  const panels = tabs.map(t => document.getElementById(t.getAttribute('aria-controls')));
  const select = (i, focus = false) => {
    if (!panels[i].hidden && tabs[i].getAttribute('aria-selected') === 'true' && !focus) return;
    panels[i].classList.remove('sf-enter');
    void panels[i].offsetWidth;
    tabs.forEach((tab,j) => {
      tab.setAttribute('aria-selected',String(i === j));
      tab.tabIndex = i === j ? 0 : -1;
      panels[j].hidden = i !== j;
      panels[j].classList.toggle('sf-enter', i === j);
    });
    if (focus) tabs[i].focus();
  };
  tabs.forEach((t,i) => {
    t.addEventListener('click',() => select(i));
    t.addEventListener('keydown', e => {
      const n = ({ArrowRight:(i+1)%tabs.length,ArrowLeft:(i+tabs.length-1)%tabs.length,ArrowDown:(i+1)%tabs.length,ArrowUp:(i+tabs.length-1)%tabs.length,Home:0,End:tabs.length-1})[e.key];
      if (n === undefined) return;
      e.preventDefault();
      select(n,true);
    });
  });
  const fromHash = (hash = location.hash) => {
    const index = ['#for','#for-employers','#for-experts'].indexOf(hash);
    if (index >= 0) select(index);
  };
  window.addEventListener('hashchange', () => fromHash());
  document.addEventListener('click', e => {
    const anchor = e.target.closest('a[href^="#for"]');
    if (anchor) fromHash(anchor.hash);
  });
  fromHash();
  const stage = hub.querySelector('.sf-stage');
  if ('IntersectionObserver' in window && stage) {
    const enter = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return;
      stage.classList.add('sf-stage-in');
      enter.disconnect();
    },{threshold:.24});
    enter.observe(stage);
  }
})();
