(() => {
  const actorSpriteRoot = new URL('../images/actor-', document.currentScript.src).href;
  const sequence = document.querySelector('.desk-sequence');
  if (!sequence) return;
  const stage = sequence.querySelector('.desk-stage');
  const set = sequence.querySelector('.desk-set');
  const shared=sequence.querySelector('#how');
  const laptop=shared.querySelector('.signal-laptop');
  const panel=shared.querySelector('#practice-panel');
  const header=document.querySelector('.site-header');
  const anchor=sequence.querySelector('.desk-laptop');
  const foreground=sequence.querySelector('.desk-foreground');
  const moving=['.desk-actor-shadow','.desk-actor','.desk-chair'].map(s=>sequence.querySelector(s));
  const deskEnd=.580, start=.607, end=.903;
  const needed=()=>sequence.dataset.deskPin==='true';
  function travel() { return Math.max(1,sequence.offsetHeight-stage.offsetHeight); }
  function navigate(i=-1) {
    if(!needed()) return false;
    const p=i<0?start+.009:start+(end-start)*(i+.36)/6;
    scrollTo({top:scrollY+sequence.getBoundingClientRect().top+travel()*p,behavior:'smooth'});
    return true;
  }
  window.speakupDesk = {navigate,start,end};
  const chapters = [...sequence.querySelectorAll('.desk-chapter')];
  const counter = sequence.querySelector('.desk-progress b');
  const parts = ['table','book-one','book-two','vase','laptop','chair'].map(key => sequence.querySelector('.desk-'+key));
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const canPin = matchMedia('(min-height: 620px)');
  if (!stage || !set || !counter || parts.some(el=>!el)) return;

  const actor = sequence.querySelector('.desk-actor');
  const shots = ['rear-a','rear-b','rear-c','rear-standing','bend','seated'].map(key => {
    const img = new Image(); img.src=actorSpriteRoot+key+'.webp'; img.alt=''; img.style.opacity='0'; return img;
  });
  actor.replaceChildren(...shots);
  let raf=0, current=0, target=0, active=-1, isPaused=false;
  const clamp = p => Math.max(0,Math.min(1,p));
  const lerp = (a,b,t) => a+(b-a)*t;
  const smooth = (p,a,b) => { const t=clamp((p-a)/(b-a)); return t*t*(3-2*t); };
  const put = (node,key,value) => node.style.setProperty('--'+key,value);
  const f = (n,u='') => n.toFixed(3)+u;

  function drop(node,p,start,end,distance,rotation) {
    const t=clamp((p-start)/(end-start));
    const fall=t<.80 ? -(1-(t/.80)**2)*distance : -Math.sin(Math.PI*(t-.80)/.20)*distance*.046;
    put(node,'part-alpha',f(smooth(t,0,.22)));
    put(node,'part-y',f(fall,'px'));
    put(node,'part-angle',f(rotation*(1-t)**2,'deg'));
  }
  function landChair(p) {
    const t=smooth(p,.762,.846);
    put(parts[5],'part-alpha',f(smooth(p,.763,.797)));
    put(parts[5],'part-x',f(lerp(186,0,t),'px'));
    put(parts[5],'part-y',f(lerp(60,0,t),'px'));
    put(parts[5],'part-scale',f(lerp(1.21,1,t)));
    put(parts[5],'part-angle',f(lerp(1.1,0,t),'deg'));
  }
  function draw(p, global=0) {
    drop(parts[0],p,-.095,.14,170,1.3);
    drop(parts[1],p,.12,.31,160,-11);
    drop(parts[2],p,.23,.39,160,8);
    drop(parts[3],p,.24,.44,205,-7);
    drop(parts[4],p,.385,.53,135,0);
    landChair(p);
    put(set,'floor-alpha',f(smooth(p,0,.15)));
    [['books',.17,.30],['vase',.31,.44],['laptop',.56,.615]].forEach(([key,a,b])=>{
      const t=smooth(p,a,b);
      put(set,'shadow-'+key,f(t));
      put(set,'spread-'+key,f(1.58-t*.58));
    });
    const chairPhase=smooth(p,.762,.846);
    put(set,'chair-shadow-x',f(186*(1-chairPhase),'px'));
    put(set,'chair-shadow-y',f(60*(1-chairPhase),'px'));
    put(set,'shadow-chair',f(smooth(p,.763,.797)));
    put(set,'screen-alpha',f(smooth(p,.62,.69)*(1-smooth(p,.835,.874))));
    put(set,'speech-alpha',f(smooth(p,.64,.69)*(1-smooth(p,.833,.862))));
    put(set,'talk',f(.22+.68*Math.abs(Math.sin(p*94)*Math.cos(p*32))));
    const speaking=String(needed() && !isPaused && p>=.595 && global<.598 && !document.hidden);
    if(sequence.dataset.speaking!==speaking)sequence.dataset.speaking=speaking;
    const second=smooth(p,.454,.592), third=smooth(p,.775,.876);
    const weights=[1-smooth(p,.455,.515),smooth(p,.515,.583)*(1-smooth(p,.762,.808)),smooth(p,.809,.858)];
    const step=p>=.809?2:p>=.515?1:0;
    chapters.forEach((el,i)=>{
      put(el,'chapter-opacity',f(weights[i]));
      put(el,'chapter-y',f(i===0?-14*second:i===1?14*(1-second)-14*third:14*(1-third),'px'));
      if (step!==active) el.setAttribute('aria-hidden',String(step!==i));
    });
    if (step!==active) { active=step; counter.textContent='0'+(step+1); }
    const arrivals=smooth(p,.610,.723);
    const entering=lerp(129,50,arrivals);
    const turn=smooth(p,.719,.748);
    const sit=smooth(p,.849,.927);
    const gait=arrivals*3.25*4;
    const walkIndex=[0,1,2,1][Math.round(gait)%4];
    const pose=sit>.72?5:sit>.24?4:turn>.53?3:walkIndex;
    shots.forEach((shot,i)=>shot.style.opacity=i===pose?'1':'0');
    const poseHeight=pose===5?.829:pose===4?.917:1;
    put(set,'seat-stretch',f((1-.157*sit)/poseHeight));
    put(set,'desk-actor-x',f(entering,'%'));
    put(set,'desk-person-alpha',f(smooth(p,.598,.632)));
    put(set,'desk-bob',f(-1.9*(1-turn)*Math.sin(gait*Math.PI/2)**2,'px'));
    const zoom=needed()?smooth(p,.946,1):0;
    const desktop=innerWidth>850;
    put(set,'desk-zoom',f(1+.28*zoom));
    put(set,'desk-pan-x',f(-zoom*(desktop?stage.clientWidth*.179:0),'px'));
    put(set,'desk-pan-y',f(zoom*(desktop?93:62),'px'));
    const takeover=needed()?smooth(global,.552,.604):0;
    put(set,'set-opacity',f(1-smooth(global,.549,.578)));
    put(sequence,'desk-copy-alpha',f(1-smooth(zoom,.04,.56)));
    sequence.dataset.phase=global>=start?'practice':p<.61?'props':p<.748?'arrival':p<.763?'standing':p<.849?'chair':p<.927?'sit':p<.946?'seated':'closeup';
    if(needed()) {
      const frame=stage.getBoundingClientRect(), src=anchor.getBoundingClientRect();
      const w=frame.width,h=frame.height;
      const navbar=header?.offsetHeight||65;
      const headingHeight=shared.querySelector('.how__title').offsetHeight;
      const gap=w<700?22:34;
      const floor=Math.max(6,h*(w<700?.18:.086));
      const aboveLaptop=navbar+headingHeight+gap+21;
      const targetW=Math.min(w*(w<700?.93:.74),862,Math.max(208,(h-floor-aboveLaptop)*880/535));
      const targetHeight=targetW*535/880;
      const targetY=h-floor-targetHeight;
      const interpolate=smooth(global,.548,.604);
      const rect=node=>{
        const b=node.getBoundingClientRect();
        return {x:b.left-frame.left,y:b.top-frame.top,w:b.width,h:b.height};
      };
      const photo=rect(parts[0]), stacked=rect(parts[1]), upper=rect(parts[2]), vase=rect(parts[3]), projected=rect(set);
      const pos=(name,a,b,t=interpolate)=>{
        ['x','y','w','h'].forEach(k=>put(shared,name+'-'+k,f(lerp(a[k],b[k],t),'px')));
      };
      const tableHeight=Math.ceil(floor+targetHeight*.24);
      const tableSurfaceH=photo.h*139/650;
      const depth=lerp(tableSurfaceH,tableHeight,interpolate);
      const left=lerp(photo.x,-w*.12,interpolate);
      const top=lerp(photo.y,h-tableHeight,interpolate);
      const width=lerp(photo.w,w*1.24,interpolate);
      put(shared,'wood-x',f(left,'px'));
      put(shared,'wood-y',f(top,'px'));
      put(shared,'wood-w',f(width,'px'));
      put(shared,'wood-h',f(depth,'px'));
      put(shared,'wood-opacity',parts[0].style.getPropertyValue('--part-alpha'));
      put(shared,'book-opacity',parts[1].style.getPropertyValue('--part-alpha'));
      put(shared,'upper-opacity',parts[2].style.getPropertyValue('--part-alpha'));
      put(shared,'vase-opacity',parts[3].style.getPropertyValue('--part-alpha'));
      // Size the props against the same laptop as the camera closes in.
      // Preserve the old tabletop contact line and horizontal centers.
      const previousBookW=Math.min(w*.15,205), previousVaseW=Math.min(w*.081,109);
      const deviceLeft=(w-targetW)*.5;
      const sideSpace=w>=900?Math.max(w*.19,deviceLeft-25):w*.205;
      const sideW=Math.min(targetW*.33,sideSpace,275), vaseW=Math.min(targetW*.25,w*.175,215);
      const bookRatio=stacked.h/Math.max(1,stacked.w);
      const closeVaseH=vaseW*(vase.h/Math.max(1,vase.w));
      const floorVase=h-floor-targetHeight*.013;
      const bookX=w<900?Math.max(5,w*(w<650?.025:.079)+(previousBookW-sideW)*.5):Math.max(12,deviceLeft-sideW-targetW*.07);
      const bookH=sideW*bookRatio;
      const closeBookY=h-floor-targetHeight*.10+(previousBookW-sideW)*bookRatio;
      pos('book',stacked,{x:bookX,y:closeBookY,w:sideW,h:bookH});
      pos('upper',upper,{x:bookX+sideW*.176,y:closeBookY-sideW*.064,w:sideW*.706,h:sideW*.706*upper.h/Math.max(1,upper.w)});
      const vaseX=w<900?Math.min(w-vaseW-5,w*(w<650?.885:.87)+(previousVaseW-vaseW)*.5):Math.min(w*.965-vaseW,deviceLeft+targetW*1.10);
      pos('vase',vase,{x:vaseX,y:floorVase-closeVaseH,w:vaseW,h:closeVaseH});
      const frameAlpha=1-smooth(global,.557,.592);
      put(foreground,'foreground-alpha',f(frameAlpha));
      ['desk-actor-x','desk-bob','desk-person-alpha','seat-stretch'].forEach(k=>put(foreground,k,set.style.getPropertyValue('--'+k)));
      put(foreground,'front-x',f(projected.x,'px'));
      put(foreground,'front-y',f(projected.y+lerp(0,190,smooth(global,.542,.598)),'px'));
      put(foreground,'front-w',f(projected.w,'px'));
      put(foreground,'front-h',f(projected.h,'px'));
      const x=lerp(src.left-frame.left,(w-targetW)/2,interpolate);
      const y=lerp(src.top-frame.top-6,targetY,interpolate);
      put(shared,'shared-device-w',f(lerp(src.width,targetW,interpolate),'px'));
      put(shared,'shared-device-x',f(x,'px'));
      put(shared,'shared-device-y',f(y,'px'));
      put(shared,'shared-device-opacity',f(smooth(p,.385,.426)));
      const deviceW=lerp(src.width,targetW,interpolate);
      const deviceH=deviceW*535/880;
      put(shared,'contact-x',f(x+deviceW*.09,'px'));
      put(shared,'contact-y',f(y+deviceH*.950,'px'));
      put(shared,'contact-w',f(deviceW*.82,'px'));
      put(shared,'contact-h',f(Math.max(4,deviceH*.053),'px'));
      put(shared,'contact-a',f(smooth(p,.475,.536)));
      put(shared,'close-set',f(takeover));
      put(shared,'close-table-height',f(tableHeight,'px'));
      put(shared,'close-prop-floor',f(floor+targetHeight*.037,'px'));
      put(shared,'close-shadow-floor',f(Math.max(0,floor-targetHeight*.058),'px'));
      const open=smooth(p,.508,.646)*(1-smooth(global,.920,.983));
      const cover=1-smooth(open,.005,.205);
      const coach=smooth(p,.555,.650)*(1-smooth(global,.569,.612));
      const app=smooth(global,.577,.620)*(1-smooth(global,.913,.945));
      put(laptop,'hinge-angle',f(-86*(1-open),'deg'));
      put(laptop,'lid-front',f(cover));
      put(laptop,'coach-screen',f(coach));
      put(laptop,'app-screen',f(app));
      put(shared,'shared-heading',f(smooth(global,.597,.632)));
      put(shared,'shared-heading-y',f(Math.max(navbar+15,targetY-headingHeight-gap),'px'));
      if(app<.30 && panel.contains(document.activeElement)) shared.querySelector('.how__title').focus({preventScroll:true});
      panel.inert=app<.30;
      sequence.dataset.closed=String(open<.005);
      const flow=clamp((global-start)/(end-start));
      shared.dispatchEvent(new CustomEvent('speakup:flow',{detail:flow}));
    } else {
      panel.inert=false;
      sequence.dataset.closed='false';
    }
  }
  function tick() {
    raf=0;
    if (!needed()) { draw(1,1); return; }
    if (isPaused) return;
    const box=sequence.getBoundingClientRect();
    target=clamp(-box.top/travel());
    if (target>=.989 || target===0) current=target;
    else current+=(target-current)*.38;
    if (Math.abs(target-current)<.001) current=target;
    draw(clamp(current/deskEnd),current);
    if(current!==target)queue();
  }
  function queue(){ if(!raf)raf=requestAnimationFrame(tick); }
  function sync() {
    sequence.dataset.deskPin=String(canPin.matches&&!reduced.matches);
    if(needed()) {
      moving.forEach(node=>foreground.append(node));
    } else {
      moving.forEach(node=>set.append(node));
    }
    if(!needed()) draw(1,1); else queue();
  }
  [reduced,canPin].forEach(q=>q.addEventListener('change',sync));
  document.getElementById('power-motion')?.addEventListener('click', (ev)=>{
    isPaused=ev.currentTarget.getAttribute('aria-pressed')==='false';
    if (isPaused) sequence.dataset.speaking='false';
    queue();
  });
  document.addEventListener('click',event=>{
    const link=event.target.closest('a[href="#how"],a[href="#features"]');
    if(link && navigate())event.preventDefault();
  });
  document.addEventListener('visibilitychange',queue);
  window.addEventListener('scroll',queue,{passive:true});
  window.addEventListener('resize',queue,{passive:true});
  sync();
})();
