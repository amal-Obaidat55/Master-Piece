(() => {
  const bounds = document.querySelector('[data-availability-form]');
  if (bounds) {
    const payload = bounds.elements.blocked;
    const list = bounds.querySelector('[data-blocked-dates]');
    const blocks = JSON.parse(payload.value || '[]');
    const date = bounds.elements.namedItem('blocked-date');
    const note = bounds.elements.namedItem('blocked-note');
    function renderBlocks() {
      list.replaceChildren();
      blocks.sort((a,b) => a.date.localeCompare(b.date));
      for (const entry of blocks) {
        const chip = document.createElement('span');
        chip.className = 'blocked-date';
        chip.textContent = entry.date + (entry.note ? ' · ' + entry.note : '');
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.textContent = '×';
        remove.setAttribute('aria-label','Remove blocked date ' + entry.date);
        remove.addEventListener('click',() => { blocks.splice(blocks.indexOf(entry),1); renderBlocks(); });
        chip.append(' ',remove);
        list.append(chip);
      }
      payload.value = JSON.stringify(blocks);
    }
    bounds.querySelector('[data-block-date]').addEventListener('click',() => {
      if (!date.value) { date.focus(); return; }
      if (blocks.length>=100 || blocks.some(item => item.date===date.value)) return;
      blocks.push({ date:date.value,note:note.value.trim() });
      date.value='';
      note.value='';
      renderBlocks();
    });
    renderBlocks();
  }

  const tabs = document.querySelector('[data-expert-tabs]');
  if (tabs) {
    function filter(name) {
      tabs.querySelectorAll('button').forEach(button => button.classList.toggle('is-on',button.dataset.expertFilter===name));
      let visible=0;
      document.querySelectorAll('[data-expert-session]').forEach(card => {
        card.hidden=name!=='all' && card.dataset.expertSession!==name;
        if (!card.hidden) visible++;
      });
      document.querySelector('[data-expert-empty]').hidden=visible>0;
    }
    tabs.addEventListener('click',event => {
      const button=event.target.closest('[data-expert-filter]');
      if (button) filter(button.dataset.expertFilter);
    });
    const initial=new URLSearchParams(location.search).get('tab');
    filter(['requested','upcoming','completed'].includes(initial) ? initial : 'all');
  }

  const clock = new Intl.DateTimeFormat('en-US',{hour:'numeric',minute:'2-digit'});
  const dayLabel = new Intl.DateTimeFormat('en-US',{weekday:'short',month:'short',day:'numeric',year:'numeric'});
  document.querySelectorAll('[data-coaching-date],[data-coaching-time]').forEach(time => {
    const date = new Date(time.dateTime);
    if (!Number.isNaN(date.getTime())) time.textContent=(time.hasAttribute('data-coaching-date') ? dayLabel : clock).format(date);
  });

  const booking = document.querySelector('[data-booking-calendar]');
  if (!booking) return;
  const key = date => [date.getFullYear(),String(date.getMonth()+1).padStart(2,'0'),String(date.getDate()).padStart(2,'0')].join('-');
  const groups = new Map();
  booking.querySelector('[data-open-slots]').content.querySelectorAll('[data-start]').forEach(item => {
    const date = new Date(item.dataset.start);
    const day = key(date);
    if (!groups.has(day)) groups.set(day,[]);
    groups.get(day).push({date,value:item.dataset.start,...item.dataset});
  });
  const today = new Date();
  const first = groups.values().next().value?.[0]?.date || today;
  let month = new Date(first.getFullYear(),first.getMonth(),1);
  let selectedDay='';
  const grid=booking.querySelector('[data-calendar]');
  const times=booking.querySelector('.time-slots');
  const next=booking.querySelector('[data-book-details]');
  const start=next.form.elements.starts;
  const title=booking.querySelector('[data-month-label]');
  const status=booking.querySelector('[data-availability-status]');

  function render() {
    const year=month.getFullYear();
    const index=month.getMonth();
    title.textContent=month.toLocaleDateString(document.documentElement.lang === 'ar' ? 'ar-JO' : 'en-US',{month:'long',year:'numeric'});
    grid.replaceChildren();
    for(const label of ['S','M','T','W','T','F','S']) {
      const weekday=document.createElement('span');
      weekday.className='weekday';
      weekday.textContent=label;
      grid.append(weekday);
    }
    for(let i=0;i<month.getDay();i++) grid.append(document.createElement('span'));
    let openDays=0;
    for(let day=1;day<=new Date(year,index+1,0).getDate();day++) {
      const date=new Date(year,index,day);
      const id=key(date);
      const open=groups.has(id);
      if (open) openDays++;
      const button=document.createElement('button');
      button.type='button';
      button.dataset.date=id;
      button.className=id===selectedDay ? 'day selected' : 'day';
      button.disabled=!open;
      button.textContent=day;
      button.setAttribute('aria-label',dayLabel.format(date)+(open ? ', available' : ''));
      grid.append(button);
    }
    status.textContent=openDays ? 'Colored dates have open session times.' : 'No open dates this month.';
    times.replaceChildren();
    for (const slot of groups.get(selectedDay) || []) {
      const button=document.createElement('button');
      button.type='button';
      button.className='time-slot';
      button.dataset.start=slot.value;
      button.textContent=clock.format(slot.date)+' · '+slot.title+' · '+slot.price;
      times.append(button);
    }
    if (!selectedDay) {
      const hint=document.createElement('p');
      hint.className='muted slot-hint';
      hint.textContent='Choose an available date to see its open times.';
      times.append(hint);
    }
    start.value='';
    next.disabled=true;
    booking.querySelector('[data-selected-title]').textContent='Choose a session';
    booking.querySelector('[data-selected-duration]').textContent='select a time';
    booking.querySelector('[data-selected-price]').textContent='Select a session to see its price';
    booking.querySelector('[data-selected-description]').textContent='';
  }
  booking.addEventListener('click',event => {
    const button=event.target.closest('button');
    if (!button) return;
    if(button.dataset.month) {
      month=new Date(month.getFullYear(),month.getMonth()+(button.dataset.month==='next' ? 1 : -1),1);
      selectedDay='';
      render();
    }
    if(button.dataset.date) {
      selectedDay=button.dataset.date;
      render();
      grid.querySelector('[data-date="'+selectedDay+'"]')?.focus();
    }
    if(button.dataset.start) {
      start.value=button.dataset.start;
      const slot=(groups.get(selectedDay) || []).find(item=>item.value===button.dataset.start);
      if (!slot) return;
      booking.querySelector('[data-selected-title]').textContent=slot.title;
      booking.querySelector('[data-selected-duration]').textContent=slot.duration+' minutes';
      booking.querySelector('[data-selected-price]').textContent=slot.price;
      booking.querySelector('[data-selected-description]').textContent=slot.description || '';
      next.disabled=false;
      times.querySelectorAll('button').forEach(item => item.classList.toggle('selected',item===button));
    }
  });
  render();
})();

