
(function () {
  const tools = document.querySelector('[data-training-filters]');
  const history = document.getElementById('training-history');
  if (!tools || !history) return;
  const search = tools.querySelector('[data-training-search]');
  const buttons = [...tools.querySelectorAll('[data-training-filter]')];
  const empty = history.querySelector('[data-training-no-matches]');
  const live = document.querySelector('[data-training-result-count]');
  let filter = 'all';
  const normalize = raw => raw.normalize('NFKC').toLocaleLowerCase().replace(/[\u0640\u064B-\u065F\u0670]/g, '').replace(/[\u0623\u0625\u0622]/g, '\u0627').trim();
  const groups = [...history.querySelectorAll('.training-history__group')].map(group => ({
    group,
    rows: [...group.querySelectorAll('[data-training-row-kind]')].map(row => ({
      row,
      name: normalize(row.querySelector('.training-history__plan h3')?.textContent || '')
    }))
  }));
  function render() {
    const query = normalize(search.value);
    let count = 0;
    for (const {group, rows} of groups) {
      let groupHasMatch = false;
      for (const {row, name} of rows) {
        const matches = (filter === 'all' || row.dataset.trainingRowKind === filter)
          && (!query || query.split(/\s+/u).every(term => name.includes(term)));
        row.hidden = !matches;
        if (matches) { groupHasMatch = true; count++; }
      }
      group.hidden = !groupHasMatch;
    }
    empty.hidden = count !== 0;
    if (live) live.textContent = live.dataset.label + ': ' + count;
  }
  buttons.forEach(button => button.addEventListener('click', () => {
    filter = button.dataset.trainingFilter;
    buttons.forEach(item => item.setAttribute('aria-pressed', String(item === button)));
    render();
  }));
  search.addEventListener('input', render);
  tools.hidden = false;
  render();
})();

