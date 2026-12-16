(() => {
    const searchInput = document.getElementById("task-search");
    const subjectFilter = document.getElementById("subject-filter");
    const priorityFilter = document.getElementById("priority-filter");
    const statusFilter = document.getElementById("status-filter");
    const clearButton = document.getElementById("clear-filters");

    if (!searchInput || !subjectFilter || !priorityFilter || !statusFilter || !clearButton) {
        return;
    }

    const resultCount = document.getElementById("task-result-count");
    const noResults = document.getElementById("no-results");

    const updateTasks = () => {
        const query = searchInput.value.trim().toLocaleLowerCase();
        const subject = subjectFilter.value;
        const priority = priorityFilter.value;
        const status = statusFilter.value;
        const tasks = Array.from(document.getElementById("task-list")?.querySelectorAll(".task-item") || []);
        let visibleCount = 0;

        tasks.forEach((task) => {
            const matches = (!query || (task.dataset.search || "").toLocaleLowerCase().includes(query))
                && (subject === "all" || task.dataset.subject === subject)
                && (priority === "all" || task.dataset.priority === priority)
                && (status === "all" || task.dataset.status === status);

            task.hidden = !matches;
            if (matches) {
                visibleCount += 1;
            }
        });

        if (resultCount) resultCount.textContent = `${visibleCount} ${visibleCount === 1 ? "task" : "tasks"}`;
        if (noResults) noResults.hidden = visibleCount > 0;
    };

    [searchInput, subjectFilter, priorityFilter, statusFilter].forEach((control) => {
        control.addEventListener("input", updateTasks);
        control.addEventListener("change", updateTasks);
    });

    clearButton.addEventListener("click", () => {
        searchInput.value = "";
        subjectFilter.value = "all";
        priorityFilter.value = "all";
        statusFilter.value = "all";
        updateTasks();
        searchInput.focus();
    });
    document.addEventListener("sortatask:workspace-updated", updateTasks);

    document.addEventListener("keydown", (event) => {
        const target = event.target;
        const isTyping = target instanceof HTMLElement
            && (target.isContentEditable || ["INPUT", "SELECT", "TEXTAREA"].includes(target.tagName));

        if (event.key === "/" && !isTyping && !event.ctrlKey && !event.metaKey && !event.altKey) {
            event.preventDefault();
            searchInput.focus();
        }
    });

    updateTasks();
})();
