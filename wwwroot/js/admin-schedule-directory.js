(() => {
 const panel = document.querySelector('.schedule-directory__panel');
 if (!panel) return;
 const footer = panel.querySelector('[data-schedule-pagination]');
 const rows = [...panel.querySelectorAll('tbody tr[data-row]')];
 const count = footer.querySelector('[data-schedule-count]');
 const nav = footer.querySelector('[data-schedule-pages]');
 const prev = footer.querySelector('[data-schedule-prev]');
 const next = footer.querySelector('[data-schedule-next]');
 const perPage = 6;
 let page = 1;
 const render = () => {
  const matching = rows.filter(row => !row.hidden);
  const pages = Math.max(1, Math.ceil(matching.length / perPage));
  page = Math.max(1, Math.min(page, pages));
  const first = (page - 1) * perPage;
  const visible = new Set(matching.slice(first,first+perPage));
  rows.forEach(row => row.toggleAttribute('data-schedule-page-hidden', !visible.has(row)));
  // Regenerate headings from the visible, filtered session rows only.
  // Existing records stay in their original server order; no records/forms are recreated.
  panel.querySelectorAll('tr[data-schedule-group]').forEach(group => group.remove());
  const groups = new Map();
  matching.slice(first,first+perPage).forEach(row => {
   const day = row.dataset.date.slice(0,10);
   if (!groups.has(day)) groups.set(day,[]);
   groups.get(day).push(row);
  });
  for (const list of groups.values()) {
   const group = document.createElement('tr');
   group.className = 'schedule-directory__group';
   group.setAttribute('data-schedule-group','');
   const cell = document.createElement('td');
   cell.colSpan = 6;
   const label = document.createElement('span');
   label.className = 'schedule-directory__group-content';
   const ns = 'http://www.w3.org/2000/svg';
   const svg = document.createElementNS(ns,'svg');
   svg.setAttribute('class','admin-icon');
   svg.setAttribute('viewBox','0 0 24 24');
   svg.setAttribute('aria-hidden','true');
   const use = document.createElementNS(ns,'use');
   use.setAttribute('href','#admin-i-calendar');
   svg.append(use);
   label.append(svg,document.createTextNode(list[0].dataset.dayLabel+' · '+list.length+' '+(list.length===1?'session':'sessions')));
   cell.append(label); group.append(cell); list[0].before(group);
  }
  count.textContent = matching.length ? `Showing ${first+1}–${Math.min(first+perPage,matching.length)} of ${matching.length} sessions` : 'No matching sessions';
  prev.disabled = page === 1;
  next.disabled = page === pages;
  nav.replaceChildren();
  for (let i=1; i<=pages; i++) {
   const button = document.createElement('button');
   button.type = 'button';
   button.className = 'schedule-directory__page';
   button.textContent = i;
   button.setAttribute('aria-label', 'Page '+i);
   if (page===i) button.setAttribute('aria-current','page');
   button.addEventListener('click', () => { page=i; render(); });
   nav.append(button);
  }
  footer.hidden=false;
 };
 const reset=()=> {page=1; render();};
 panel.querySelectorAll('.filters input,select[data-filter]').forEach(field => {
   field.addEventListener(field.matches('select')?'change':'input',reset);
 });
 prev.addEventListener('click',()=>{page--;render();});
 next.addEventListener('click',()=>{page++;render();});
 render();
})();