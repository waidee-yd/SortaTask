(() => {
    const dialog = document.getElementById("task-delete-dialog");
    const message = document.getElementById("task-delete-message");
    if (!(dialog instanceof HTMLDialogElement) || !message) return;

    let pendingForm = null;

    document.querySelectorAll("form[data-confirm-delete]").forEach(form => {
        form.addEventListener("submit", event => {
            if (form.dataset.confirmed === "true") {
                delete form.dataset.confirmed;
                return;
            }

            event.preventDefault();
            pendingForm = form;
            message.textContent = `“${form.dataset.confirmDelete}” will be permanently removed.`;
            dialog.showModal();
        });
    });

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
