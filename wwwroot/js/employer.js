const toolbar = document.querySelector('.job-toolbar');
if (toolbar) {
    const search = toolbar.querySelector('[data-search]');
    const status = toolbar.querySelector('[data-job-status], [data-app-status]');
    const listings = toolbar.nextElementSibling;
    const rows = listings.querySelectorAll('tbody tr[data-status], [data-managed-job][data-status], [data-applicant-card][data-status]');
    const count = listings.querySelector('[data-managed-job-count], [data-applicant-count]');
    const noun = count?.hasAttribute('data-applicant-count') ? 'result' : 'job';
    const empty = listings.querySelector('[data-managed-jobs-empty], [data-applicants-empty]');
    const filter = () => {
        const query = search.value.trim().toLowerCase();
        let visible = 0;
        rows.forEach(row => {
            const fields = row.querySelectorAll('[data-managed-job-search]');
            const text = fields.length ? Array.from(fields, field => field.textContent).join(' ') : row.textContent;
            row.hidden = !text.toLowerCase().includes(query) ||
                (status.value !== 'all' && row.dataset.status !== status.value);
            if (!row.hidden) visible++;
        });
        if (count) count.textContent = visible + ' ' + noun + (visible === 1 ? '' : 's');
        if (empty) empty.hidden = visible !== 0;
    };
    search.addEventListener('input', filter);
    status.addEventListener('change', filter);
}

document.querySelectorAll('[data-page-filter]').forEach(select => {
    select.addEventListener('change', () => location.assign(select.value));
});

document.querySelectorAll('[data-submit-change]').forEach(select => {
    select.addEventListener('change', () => select.form.requestSubmit());
});

document.querySelectorAll('[data-open-dialog]').forEach(button => {
    button.addEventListener('click', () => document.getElementById(button.dataset.openDialog)?.showModal());
});

document.querySelectorAll('[data-close-dialog]').forEach(button => {
    button.addEventListener('click', () => button.closest('dialog').close());
});

const candidate = document.querySelector('[data-application-picker]');
const job = document.querySelector('[data-interview-job]');
if (candidate && job) {
    const selectJob = () => { job.value = candidate.selectedOptions[0].dataset.job; };
    candidate.addEventListener('change', selectJob);
    job.addEventListener('change', () => {
        if (candidate.selectedOptions[0].dataset.job !== job.value) {
            candidate.value = Array.from(candidate.options).find(option => option.dataset.job === job.value).value;
        }
    });
    selectJob();
}

document.querySelector('dialog[data-open-on-load="yes"]')?.showModal();

const notificationTabs = document.querySelector('.notification-tabs');
if (notificationTabs) {
    notificationTabs.addEventListener('click', event => {
        const button = event.target.closest('button[data-status]');
        if (!button) return;
        const unreadOnly = button.dataset.status === 'unread';
        notificationTabs.querySelectorAll('button').forEach(item => {
            const selected = item === button;
            item.classList.toggle('is-on', selected);
            if (item.hasAttribute('aria-pressed')) item.setAttribute('aria-pressed', String(selected));
        });
        const timeline = document.querySelector('[data-notification-timeline]');
        const items = (timeline || document).querySelectorAll('[data-notification]');
        items.forEach(item => {
            item.hidden = unreadOnly && item.dataset.read !== 'no';
        });
        if (timeline) {
            timeline.querySelectorAll('[data-notification-day]').forEach(day => {
                day.hidden = !day.querySelector('[data-notification]:not([hidden])');
            });
            timeline.querySelector('[data-notification-empty]').hidden = unreadOnly || items.length > 0;
            timeline.querySelector('[data-notification-unread-empty]').hidden =
                !unreadOnly || Array.from(items).some(item => !item.hidden);
        }
    });
}
