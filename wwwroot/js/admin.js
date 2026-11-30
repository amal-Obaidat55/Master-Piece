const adminViews = $('[data-view]') ? $$('[data-view]') : [];
const adminLinks = $$('.sidebar .side-nav .side-link');

function showAdminRoute() {
  if (!adminViews.length) return;
  const [section, tab] = location.hash.slice(1).split('/');
  const view = adminViews.find(item => item.dataset.view === section) || adminViews[0];
  const name = view.dataset.view;
  adminViews.forEach(item => item.hidden = item !== view);
  const path = location.pathname.split('/').pop();
  let active = adminLinks.find(link => link.getAttribute('href') === 'admin.html#' + name);
  if (!active) active = adminLinks.find(link => link.getAttribute('href') === path);
  adminLinks.forEach(link => {
    link.classList.toggle('is-active', link === active);
    if (link === active) link.setAttribute('aria-current','page');
    else link.removeAttribute('aria-current');
  });
  const tabs = $$('[data-sub]',view);
  const selected = tabs.find(item => item.dataset.sub === tab) || tabs[0];
  tabs.forEach(item => item.hidden = item !== selected);
  $$('.admin-tabs a',view).forEach(link => {
    if (link.getAttribute('href') === '#' + name + '/' + selected?.dataset.sub)
      link.setAttribute('aria-current','page');
    else link.removeAttribute('aria-current');
  });
  const label = active?.querySelector('.side-label')?.textContent;
  if (label) $('.topbar__crumb').textContent = 'Admin · ' + label;
  document.body.classList.remove('drawer-open');
  drawAllCharts();
}

window.addEventListener('hashchange',showAdminRoute);
showAdminRoute();

function filterAdminTable(panel) {
  const search = ($('input[type="search"]',panel)?.value || '').trim().toLowerCase();
  const filters = $$('select[data-filter]',panel);
  $$('tbody tr',panel).forEach(row => {
    row.hidden = !row.textContent.toLowerCase().includes(search) || filters.some(select => {
      if (!select.value) return false;
      const key = select.dataset.filter;
      if (key === 'range') {
        const date = new Date(row.dataset.date);
        const now = new Date();
        return date < now || date > new Date(now.getTime() + Number(select.value) * 86400000);
      }
      return (row.dataset[key] || '').toLowerCase() !== select.value.toLowerCase();
    });
  });
}

$$('.filters').forEach(form => form.addEventListener('submit',event => event.preventDefault()));
$$('.filters input[type="search"],select[data-filter]').forEach(field => {
  if (field.value && field.closest('.panel')) filterAdminTable(field.closest('.panel'));
  field.addEventListener(field.matches('select') ? 'change' : 'input',() => {
    const panel = field.closest('.panel');
    if (panel) filterAdminTable(panel);
  });
});

document.addEventListener('keydown',event => {
  const trigger = event.target.closest('[data-open][role="button"]');
  if (!trigger || !['Enter',' '].includes(event.key)) return;
  event.preventDefault();
  trigger.click();
});
document.addEventListener('click',event => {
  const trigger = event.target.closest('[data-open]');
  if (!trigger) return;
  const row = trigger.closest('[data-row]');
  const modal = document.getElementById(trigger.dataset.open);
  if (!modal) return;
  const form = $('form',modal);
  if (trigger.dataset.kind && form?.elements.kind) form.elements.kind.value = trigger.dataset.kind;
  if (trigger.dataset.adminDelete) $('#delete-user-form input[name="id"]').value = trigger.dataset.adminDelete;
  if (trigger.dataset.record && form) {
    const origin = trigger.dataset.deleteFromForm && document.getElementById(trigger.dataset.deleteFromForm);
    form.elements.id.value = row?.dataset.id || origin?.elements.id.value || 0;
    form.elements.kind.value = trigger.dataset.record;
    form.elements.tab.value = trigger.closest('[data-sub]')?.dataset.sub || '';
    if (origin) origin.closest('.modal').hidden = true;
  }
  const questionDelete = modal.querySelector('[data-delete-from-form]');
  if (questionDelete) questionDelete.hidden = !row?.dataset.id;
  if (trigger.hasAttribute('data-admin-detail') && row) {
    $('[data-title]',modal).textContent = row.dataset.detailTitle;
    $('[data-detail-body]',modal).textContent = row.dataset.detail || 'No additional details available.';
  }
});

const accessForm = $('#role-access-form');
if (accessForm) {
  const modal = $('#modal-disable-page');
  const reason = $('#disable-page-reason');
  const disabled = new Set($$('[data-disabled-path]').map(item => item.dataset.disabledPath));
  let selected = '';
  $$('.role-page-grid').forEach(grid => {
    const cards = $$('.role-page-card',grid);
    let enabled = 0;
    cards.forEach(card => {
      const path = decodeURIComponent($('a[href]',card).pathname).toLowerCase();
      const toggle = $('input[type="checkbox"]',card);
      toggle.checked = !disabled.has(path);
      if (toggle.checked) enabled++;
      toggle.addEventListener('change',() => {
        if (toggle.checked) {
          setAccess(path,true,'');
          return;
        }
        toggle.checked = true;
        selected = path;
        $('#disable-page-name').textContent = $('h3',card).textContent;
        reason.value = '';
        modal.hidden = false;
        document.body.style.overflow = 'hidden';
        reason.focus();
      });
    });
    const pill = $('.panel__head .pill',grid.closest('.panel'));
    if (pill) pill.textContent = enabled + ' pages enabled';
  });
  modal.addEventListener('click',event => {
    if (event.target.closest('[data-disable-cancel]') || event.target === modal) {
      modal.hidden = true;
      document.body.style.overflow = '';
    }
    if (event.target.closest('[data-disable-confirm]') && reason.reportValidity() && reason.value.trim()) {
      setAccess(selected,false,reason.value.trim());
    }
  });
  function setAccess(path,enabled,message) {
    accessForm.elements.path.value = path;
    accessForm.elements.enabled.value = String(enabled);
    accessForm.elements.reason.value = message;
    accessForm.requestSubmit();
  }
}

