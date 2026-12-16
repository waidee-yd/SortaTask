(() => {
    const searchInput = document.getElementById("subject-search");
    const clearButton = document.getElementById("clear-subject-filters");
    const subjectGrid = document.getElementById("subject-grid");
    const resultCount = document.getElementById("subject-result-count");
    const noResults = document.getElementById("subject-no-results");

    if (!searchInput) return;

    const updateSubjects = () => {
        const tiles = Array.from(document.getElementById("subject-grid")?.querySelectorAll(".notebook-card") || []);
        const query = searchInput.value.trim().toLocaleLowerCase();
        let visibleCount = 0;

        tiles.forEach((tile) => {
            const haystack = (tile.dataset.search || "").toLocaleLowerCase();
            const matches = !query || haystack.includes(query);
            tile.hidden = !matches;
            if (matches) visibleCount += 1;
        });

        if (resultCount) resultCount.textContent = `${visibleCount}`;
        if (noResults) noResults.hidden = visibleCount > 0;
    };

    searchInput.addEventListener("input", updateSubjects);
    document.addEventListener("sortatask:workspace-updated", updateSubjects);

    if (clearButton) {
        clearButton.addEventListener("click", () => {
            searchInput.value = "";
            updateSubjects();
            searchInput.focus();
        });
    }

    document.addEventListener("keydown", (event) => {
        const active = document.activeElement;
        const tag = active?.tagName;
        const isEditable = Boolean(active?.isContentEditable);

        if (
            event.key === "/"
            && !isEditable
            && tag !== "INPUT"
            && tag !== "TEXTAREA"
            && tag !== "SELECT"
        ) {
            event.preventDefault();
            searchInput.focus();
        }
    });
})(); 