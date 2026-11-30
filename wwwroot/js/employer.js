const toolbar = document.querySelector('.job-toolbar');
if (toolbar) {
    const search = toolbar.querySelector('[data-search]');
    const status = toolbar.querySelector('[data-job-status], [data-app-status]');
    const rows = toolbar.nextElementSibling.querySelectorAll('tbody tr[data-status]');
    const filter = () => {
        const query = search.value.trim().toLowerCase();
        rows.forEach(row => {
            row.hidden = !row.textContent.toLowerCase().includes(query) ||
                (status.value !== 'all' && row.dataset.status !== status.value);
        });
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
        notificationTabs.querySelectorAll('button').forEach(item => item.classList.toggle('is-on', item === button));
        document.querySelectorAll('[data-notification]').forEach(item => {
            item.hidden = button.dataset.status === 'unread' && item.dataset.read !== 'no';
        });
    });
}
