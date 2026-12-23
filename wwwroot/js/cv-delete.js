const cvDeleteDialog = $('#cv-delete-dialog');
const cvDeleteForm = $('form', cvDeleteDialog);
const cvDeleteEntry = $('[data-delete-value]', cvDeleteDialog);
const cvDeleteActions = new Map([
  ['resume', { path: '/JobSeeker/DeleteCv', title: 'Delete this CV?', confirm: 'Delete CV', note: 'Your reports stay in CV history. Upload a CV to analyze it again or create a new Word draft.' }],
  ['analysis', { path: '/JobSeeker/DeleteCvAnalysis', title: 'Delete this analysis?', confirm: 'Delete analysis', note: 'This removes the report from CV history.' }]
]);

$$('[data-delete-kind]').forEach(button => {
  button.addEventListener('click', () => {
    const kind = button.dataset.deleteKind;
    const action = cvDeleteActions.get(kind);
    if (!action) return;

    cvDeleteForm.action = action.path;
    cvDeleteEntry.name = kind;
    cvDeleteEntry.value = button.dataset.deleteId;
    $('#cv-delete-title').textContent = action.title;
    $('[data-delete-label]', cvDeleteDialog).textContent = button.dataset.deleteName;
    $('[data-delete-note]', cvDeleteDialog).textContent = action.note;
    $('[data-delete-confirm]', cvDeleteDialog).textContent = action.confirm;
    cvDeleteDialog.showModal();
  });
});

$('[data-cancel]', cvDeleteDialog).addEventListener('click', () => cvDeleteDialog.close());
