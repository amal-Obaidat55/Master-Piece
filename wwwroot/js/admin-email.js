const emailForm = document.querySelector('[data-email-recipients]');
emailForm?.querySelector('[data-email-result]')?.focus();

const selectEveryone = emailForm?.querySelector('[name="sendToAll"]');
if (selectEveryone) {
  const recipients = Array.from(emailForm.querySelectorAll('[name="recipient"]'));
  const count = emailForm.querySelector('[data-email-count]');

  function updateRecipients() {
    for (const recipient of recipients) recipient.disabled = selectEveryone.checked;
    const selected = selectEveryone.checked ? recipients.length : recipients.filter(recipient => recipient.checked).length;
    count.textContent = `${selected} selected`;
  }

  emailForm.addEventListener('change', updateRecipients);
  emailForm.addEventListener('submit', event => {
    if (event.defaultPrevented) return;
    if (!selectEveryone.checked && !recipients.some(recipient => recipient.checked)) {
      event.preventDefault();
      count.textContent = 'Choose at least one recipient.';
      selectEveryone.focus();
    }
  });
  updateRecipients();
}
