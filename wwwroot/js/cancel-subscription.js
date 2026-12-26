/* Delegated, because the checkout replaces <main> after a payment. */
(() => {
    "use strict";
    document.addEventListener("click", event => {
        const button = event.target.closest?.("[data-cancel-open]");
        if (button) button.parentElement.querySelector("[data-cancel-dialog]").showModal();
    });
    document.addEventListener("submit", event => {
        const form = event.target;
        if (!form.matches("[data-cancel-form]")) return;
        if (form.dataset.sent) { event.preventDefault(); return; }
        form.dataset.sent = "true";
    });
    window.addEventListener("pageshow", () => document.querySelectorAll("[data-cancel-form]").forEach(form => delete form.dataset.sent));
})();
