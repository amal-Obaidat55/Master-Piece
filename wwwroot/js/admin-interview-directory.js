(() => {
 const panel = document.querySelector('.interview-directory__panel');
 if (!panel) return;
 const footer = panel.querySelector('[data-interview-pagination]');
 const rows = [...panel.querySelectorAll('tbody tr[data-row]')];
 const count = footer.querySelector('[data-interview-count]');
 const nav = footer.querySelector('[data-interview-pages]');
 const prev = footer.querySelector('[data-interview-prev]');
 const next = footer.querySelector('[data-interview-next]');
 const perPage = 6;
 let page = 1;
 const render = () => {
  const matching = rows.filter(row => !row.hidden);
  const pages = Math.max(1, Math.ceil(matching.length / perPage));
  page = Math.max(1, Math.min(page, pages));
  const first = (page - 1) * perPage;
  const visible = new Set(matching.slice(first,first+perPage));
  rows.forEach(row => row.toggleAttribute('data-interview-page-hidden', !visible.has(row)));
  count.textContent = matching.length ? `Showing ${first+1}–${Math.min(first+perPage,matching.length)} of ${matching.length} interviews` : 'No matching interviews';
  prev.disabled = page === 1;
  next.disabled = page === pages;
  nav.replaceChildren();
  for (let i=1; i<=pages; i++) {
   const button = document.createElement('button');
   button.type = 'button';
   button.className = 'interview-directory__page';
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