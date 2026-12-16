(() => {
    const dialog = document.getElementById("task-delete-dialog");
    const message = document.getElementById("task-delete-message");
    const title = document.getElementById("task-delete-title");
    const kind = document.getElementById("task-delete-kind");
    const cancel = document.getElementById("task-delete-cancel");
    const confirmButton = document.getElementById("task-delete-confirm");
    if (!(dialog instanceof HTMLDialogElement) || !message || !title || !kind || !cancel || !confirmButton) return;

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
        const itemType = form.dataset.confirmType || "item";
        const itemName = form.dataset.confirmDelete || "This item";
        kind.textContent = itemType.toUpperCase() + " ACTION";
        title.textContent = "Delete this " + itemType + "?";
        message.textContent = `“${itemName}” will be permanently removed.`;
        cancel.textContent = "Keep " + itemType;
        confirmButton.textContent = "Delete " + itemType;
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
