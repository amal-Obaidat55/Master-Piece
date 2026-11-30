const cvForm = $('#cv-form');
const dropzone = $('#dz');
const fileInput = $('#cv-file');
const cvError = $('#cv-error');
const descriptionBox = cvForm.jobDescription;

function takeFile(file) {
  if (!file) return;
  const accepted = /\.(pdf|docx|txt)$/i.test(file.name) && file.size <= 5000000;
  if (!accepted) {
    fileInput.value = '';
    cvError.textContent = 'Choose a PDF, DOCX or TXT up to 5 MB.';
    cvError.hidden = false;
    return;
  }
  const files = new DataTransfer();
  files.items.add(file);
  fileInput.files = files.files;
  dropzone.classList.add('has-file');
  $('[data-dz-title]', dropzone).textContent = file.name;
  $('[data-dz-sub]', dropzone).textContent = Math.round(file.size / 1024) + ' KB — click to replace';
  $$('input[name="savedCv"]').forEach(radio => { radio.checked = false; });
  cvError.hidden = true;
}

fileInput.addEventListener('change', () => takeFile(fileInput.files[0]));
['dragenter', 'dragover'].forEach(name => dropzone.addEventListener(name, event => {
  event.preventDefault();
  dropzone.classList.add('is-over');
}));
['dragleave', 'drop'].forEach(name => dropzone.addEventListener(name, event => {
  event.preventDefault();
  dropzone.classList.remove('is-over');
}));
dropzone.addEventListener('drop', event => takeFile(event.dataTransfer.files[0]));

cvForm.addEventListener('change', event => {
  if (event.target.name !== 'savedCv') return;
  fileInput.value = '';
  dropzone.classList.remove('has-file');
  $('[data-dz-title]', dropzone).textContent = 'Drop your CV here';
  $('[data-dz-sub]', dropzone).textContent = 'or click to choose a file';
  cvError.hidden = true;
});

$$('[data-resume]').forEach(button => button.addEventListener('click', event => {
  event.preventDefault();
  $('#modal-delete-cv input[name="resume"]').value = button.dataset.resume;
}));

$('#saved-jd').addEventListener('change', function () {
  const option = this.selectedOptions[0];
  if (!option.value) return;
  cvForm.jobTitle.value = option.dataset.title;
  descriptionBox.value = option.dataset.text;
  this.value = '';
  updateCount();
});

function updateCount() {
  const length = descriptionBox.value.length;
  $('#jd-count').textContent = length ? length.toLocaleString() + ' / 8,000' : '';
}
descriptionBox.addEventListener('input', updateCount);
updateCount();

cvForm.addEventListener('submit', event => {
  if (!validateForm(cvForm)) { event.preventDefault(); return; }
  if (event.submitter?.id === 'btn-save-description') { fileInput.value = ''; return; }
  if (!fileInput.files.length && !$('input[name="savedCv"]:checked')) {
    event.preventDefault();
    cvError.hidden = false;
    cvError.textContent = 'Upload a CV or choose a saved one.';
    return;
  }
  if ($('#results')) $('#results').hidden = true;
  $('#analyzing').hidden = false;
  $('#btn-analyze').disabled = true;
});

$('#btn-reanalyze')?.addEventListener('click', () => {
  window.scrollTo({ top: 0, behavior: 'smooth' });
  descriptionBox.focus({ preventScroll: true });
});

$('#btn-optimize')?.addEventListener('click', () => {
  $('#opt-start').hidden = true;
  $('#opt-result').hidden = false;
});
$('#opt-copy')?.addEventListener('click', async () => {
  await navigator.clipboard.writeText($('#opt-text').value);
  showToast('Copied to clipboard.', 'ok');
});
$('#opt-download')?.addEventListener('click', () => {
  const link = document.createElement('a');
  const url = URL.createObjectURL(new Blob([$('#opt-text').value], { type: 'text/plain' }));
  link.href = url;
  link.download = 'formatted-cv.txt';
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
});
