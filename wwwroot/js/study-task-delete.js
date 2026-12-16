(() => {
    const dialog = document.getElementById("task-delete-dialog");
    const message = document.getElementById("task-delete-message");
    if (!(dialog instanceof HTMLDialogElement) || !message) return;

    let pendingForm = null;

    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.matches("form[data-confirm-delete]")) return;
        if (form.dataset.confirmed === "true") {
            delete form.dataset.confirmed;
            return;
        }

        event.preventDefault();
        pendingForm = form;
        message.textContent = `“${form.dataset.confirmDelete}” will be permanently removed.`;
        dialog.showModal();
    }, true);

    dialog.addEventListener("close", () => {
        if (dialog.returnValue !== "confirm" || !pendingForm) {
            pendingForm = null;
            return;
        }

        const form = pendingForm;
        pendingForm = null;
        form.dataset.confirmed = "true";
        form.requestSubmit();
    });
})();
