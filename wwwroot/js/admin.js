const adminViews = $('[data-view]') ? $$('[data-view]') : [];
const adminLinks = $$('.sidebar .side-nav .side-link');

function showAdminRoute() {
  if (!adminViews.length) return;
  const [section, tab] = location.hash.slice(1).split('/');
  const view = adminViews.find(item => item.dataset.view === section) || adminViews[0];
  const name = view.dataset.view;
  adminViews.forEach(item => item.hidden = item !== view);
  const path = location.pathname.replace(/\/$/, '').toLowerCase();
  let active = adminLinks.find(link => link.dataset.adminSection === name);
  if (!active) active = adminLinks.find(link => link.getAttribute('href') === '/Admin/Dashboard#' + name);
  if (!active) active = adminLinks.find(link => link.pathname.toLowerCase() === path && !link.hash);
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
  const reasonPreview = $('[data-preview-reason]', modal);
  function updateReasonPreview() { reasonPreview.textContent = reason.value.trim() || 'Enter the reason to preview it here.'; }
  reason.addEventListener('input', updateReasonPreview);
  const disabled = new Set($$('[data-disabled-path]').map(item => item.dataset.disabledPath));
  let selected = '';
  let selectedToggle;
  $$('.role-page-grid').forEach(grid => {
    const cards = $$('.role-page-card',grid);
    let enabled = 0;
    cards.forEach(card => {
      const path = card.dataset.workspacePath.toLowerCase();
      const toggle = $('input[type="checkbox"]',card);
      const sharedEntry = path === '/account/login' || path === '/home/index';
      toggle.checked = sharedEntry || !disabled.has(path);
      toggle.disabled = sharedEntry;
      if (sharedEntry) toggle.closest('label').title = 'This shared entry page stays available.';
      if (toggle.checked) enabled++;
      toggle.addEventListener('change',() => {
        if (toggle.checked) {
          setAccess(path,true,'');
          return;
        }
        toggle.checked = true;
        selected = path;
        selectedToggle = toggle;
        $('#disable-page-name').textContent = $('h3',card).textContent;
        reason.value = '';
        reason.setCustomValidity('');
        updateReasonPreview();
        openModal(modal.id, toggle);
      });
    });
    const pill = $('.panel__head .pill',grid.closest('.panel'));
    if (pill) pill.textContent = enabled + ' pages enabled';
  });
  const roleCount = $('.role-toolbar .muted');
  if (roleCount) roleCount.textContent = `3 workspaces · ${$$('.role-page-card').length} pages`;
  modal.addEventListener('click',event => {
    if (event.target.closest('[data-disable-cancel]') || event.target === modal) {
      dismiss();
      return;
    }
    if (event.target.closest('[data-disable-confirm]')) {
      reason.value = reason.value.trim();
      if (selected && reason.reportValidity()) setAccess(selected,false,reason.value);
    }
  });
  modal.addEventListener('keydown', event => {
    if (event.key === 'Escape') {
      event.stopPropagation();
      dismiss();
    }
  });
  function dismiss() {
    closeModal(modal);
    selected = '';
    selectedToggle?.focus();
  }
  function setAccess(path,enabled,message) {
    accessForm.elements.path.value = path;
    accessForm.elements.enabled.value = String(enabled);
    accessForm.elements.reason.value = message;
    $('[data-disable-confirm]', modal).disabled = true;
    accessForm.requestSubmit();
  }
}

$$('[data-welcome-preview] [data-preview-input]').forEach(preview => {
  const input = document.getElementById(preview.dataset.previewInput);
  function update() { preview.textContent = input.value.trim() || preview.dataset.previewDefault; }
  input.addEventListener('input', update);
  update();
});

