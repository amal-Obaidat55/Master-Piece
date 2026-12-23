(() => {
  const select = document.getElementById('job-template-select');
  const button = document.getElementById('job-template-apply');
  const description = document.getElementById('jobDescription');
  if (!select || !button || !description) return;
  button.addEventListener('click', () => {
    if (!select.value) { select.focus(); return; }
    const template = document.getElementById(`job-template-${select.value}`);
    if (!template) return;
    const text = template.value.trim();
    if (!text) return;
    if (text.length > description.maxLength) {
      window.alert('This template is longer than the allowed job description. Choose another template or shorten it in Site Content.');
      return;
    }
    if (description.value.trim() && !window.confirm('Replace your current job description with the selected template? Your current text will be lost.')) return;
    description.value = text;
    description.dispatchEvent(new Event('input', { bubbles: true }));
    description.focus();
  });
})();
