(() => {
  const form = document.getElementById("job-form");
  if (!form?.classList.contains("job-editor-form")) return;
  const read = name => form.elements.namedItem(name)?.value?.trim() || "";
  const update = () => {
    const title = form.querySelector("[data-job-summary-title]");
    title.textContent = read("title") || title.dataset.emptyLabel;
    for (const tag of form.querySelectorAll("[data-job-summary-field]")) {
      tag.textContent = read(tag.dataset.jobSummaryField);
      tag.hidden = !tag.textContent;
    }
    for (const row of form.querySelectorAll("[data-job-check]")) {
      const ready = Boolean(read(row.dataset.jobCheck));
      row.dataset.ready = String(ready);
      row.querySelector("[data-job-check-status]").textContent = ready ? "Complete" : "Required";
    }
  };
  form.addEventListener("input", update);
  form.addEventListener("change", update);
  form.closest("main")?.querySelector("[data-ai-result]")?.addEventListener("click", update);
  update();
})();