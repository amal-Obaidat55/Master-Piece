const pageMessage = document.querySelector('[data-page-message]').dataset.pageMessage;
if (typeof showToast === 'function') showToast(pageMessage, 'info');
