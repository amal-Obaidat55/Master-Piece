(() => {
  const section = document.getElementById('story');
  const paragraph = document.getElementById('manifesto');
  if (!section || !paragraph) return;
  const header = document.querySelector('.site-header');
  const actor=section.querySelector('.story-actor');
  const frames=[...actor.querySelectorAll('img')];
  const clamp=n=>Math.max(0,Math.min(1,n));
  const ease=(n,a,b)=>{const t=clamp((n-a)/(b-a));return t*t*(3-2*t);};
  function body(progress) {
    const stop=innerWidth<700?23:16;
    section.dataset.actorExit=String(progress>.908);
    const arrival=ease(progress,-.17,.19);
    const exit=ease(progress,.905,1.04);
    const x=112+(stop-112)*arrival+(115-stop)*exit;
    const standing=progress>=.185 && progress<=.908;
    const stride=(standing?0:(progress<.185?arrival:exit))*18;
    const pose=standing?0:1+Math.round(stride)%4;
    actor.style.setProperty('--story-actor-x',x+'%');
    actor.style.setProperty('--story-actor-a',ease(progress,-.18,-.01)*(1-ease(progress,1,1.045)));
    frames.forEach((img,i)=>{
      img.style.opacity=i===pose?'1':'0';
      if(i)img.style.transform=progress>.908?'scaleX(-1)':'none';
    });
  }
  const motion = matchMedia('(min-height: 500px) and (prefers-reduced-motion: no-preference)');
  const letters = [];
  for (const word of paragraph.querySelectorAll('.w')) {
    const pieces = Array.from(word.textContent, character => {
      const letter = document.createElement('span');
      letter.className = 'story-char';
      letter.textContent = character;
      letters.push(letter);
      return letter;
    });
    word.replaceChildren(...pieces);
  }
  // Screen readers still get the original full paragraph through aria-label.
  const total = letters.length;
  if (!total) return;
  let frame = 0, written = -1, caret = null;
  function paint(next) {
    if (next === written) return;
    if (caret) caret.classList.remove('is-caret');
    if (next > written) {
      for (let i = Math.max(0,written); i < next; i++) letters[i].classList.add('is-written');
    } else {
      for (let i = next; i < written; i++) letters[i].classList.remove('is-written');
    }
    caret = next < total ? letters[Math.max(0,next - 1)] : null;
    if (caret) caret.classList.add('is-caret');
    written = next;
  }
  function show() {
    frame = 0;
    if (!motion.matches) { paint(total); return; }
    const top = section.getBoundingClientRect().top;
    const travel = section.clientHeight - innerHeight;
    if (travel <= 0) { paint(total); return; }
    const raw=-top/travel;
    body(raw);
    const position=clamp(raw);
    paint(Math.floor(total * Math.max(0,Math.min(1,(position - .02) / .89))));
  }
  function queue() {
    if (!frame) frame = requestAnimationFrame(show);
  }
  function layout() {
    section.style.setProperty('--story-nav',(header?.offsetHeight || 72) + 'px');
    section.classList.toggle('story-is-pinned',motion.matches);
    queue();
  }
  motion.addEventListener('change',layout);
  window.addEventListener('resize',layout,{passive:true});
  window.addEventListener('scroll',queue,{passive:true});
  layout();
})();
