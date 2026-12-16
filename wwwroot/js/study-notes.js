(() => {
    // 1. Live search & filter on StudyNotes/Index
    const searchInput = document.getElementById("note-search");
    const linkFilter = document.getElementById("note-link-filter");
    const clearButton = document.getElementById("clear-note-filters");
    const notesList = document.getElementById("notes-list");
    const resultCount = document.getElementById("note-result-count");
    const noResults = document.getElementById("note-no-results");

    if (searchInput) {
        const updateNotes = () => {
            const notes = Array.from(document.getElementById("notes-list")?.querySelectorAll(".note-paper-card") || []);
            const query = searchInput.value.trim().toLocaleLowerCase();
            const linkState = linkFilter ? linkFilter.value : "all";
            let visibleCount = 0;

            notes.forEach((note) => {
                const haystack = (note.dataset.search || "").toLocaleLowerCase();
                const matches = (!query || haystack.includes(query))
                    && (linkState === "all" || note.dataset.linked === linkState);
                note.hidden = !matches;
                if (matches) visibleCount += 1;
            });

            if (resultCount) resultCount.textContent = `${visibleCount}`;
            if (noResults) noResults.hidden = visibleCount > 0;
        };

        [searchInput, linkFilter].forEach((el) => {
            if (!el) return;
            el.addEventListener("input", updateNotes);
            el.addEventListener("change", updateNotes);
        });

        if (clearButton) {
            clearButton.addEventListener("click", () => {
                searchInput.value = "";
                if (linkFilter) linkFilter.value = "all";
                updateNotes();
                searchInput.focus();
            });
        }
        document.addEventListener("sortatask:workspace-updated", updateNotes);

        document.addEventListener("keydown", (event) => {
            const tag = document.activeElement?.tagName;
            if (event.key === "/" && tag !== "INPUT" && tag !== "TEXTAREA" && tag !== "SELECT") {
                event.preventDefault();
                searchInput.focus();
            }
        });
    }

    // 2. Inline Subject Creation inside StudyNotes Create/Edit
    const subjectSelect = document.getElementById("note-subject-select");
    const subjectDrawer = document.getElementById("inline-subject-drawer");
    const newSubjectName = document.getElementById("inline-subject-name");
    const newSubjectColor = document.getElementById("inline-subject-color");
    const saveSubjectBtn = document.getElementById("inline-subject-save");
    const cancelSubjectBtn = document.getElementById("inline-subject-cancel");
    const inlineSubjectError = document.getElementById("inline-subject-error");

    if (subjectSelect && subjectDrawer) {
        let previousValue = subjectSelect.value;

        subjectSelect.addEventListener("change", () => {
            if (subjectSelect.value === "__new__") {
                subjectDrawer.hidden = false;
                if (inlineSubjectError) inlineSubjectError.textContent = "";
                if (newSubjectName) newSubjectName.focus();
            } else {
                previousValue = subjectSelect.value;
                subjectDrawer.hidden = true;
            }
        });

        subjectDrawer.querySelectorAll(".inline-swatch").forEach((pill) => {
            pill.addEventListener("click", () => {
                if (newSubjectColor && pill.dataset.color) {
                    newSubjectColor.value = pill.dataset.color;
                }
            });
        });

        if (cancelSubjectBtn) {
            cancelSubjectBtn.addEventListener("click", () => {
                subjectDrawer.hidden = true;
                subjectSelect.value = previousValue;
                if (newSubjectName) newSubjectName.value = "";
                if (inlineSubjectError) inlineSubjectError.textContent = "";
            });
        }

        if (saveSubjectBtn) {
            saveSubjectBtn.addEventListener("click", async () => {
                const name = (newSubjectName?.value || "").trim();
                const colorTag = newSubjectColor?.value || "#1e563a";

                if (!name) {
                    if (inlineSubjectError) inlineSubjectError.textContent = "Enter a course name first.";
                    newSubjectName?.focus();
                    return;
                }

                const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
                const formData = new URLSearchParams();
                formData.append("name", name);
                formData.append("colorTag", colorTag);
                if (tokenInput) {
                    formData.append("__RequestVerificationToken", tokenInput.value);
                }

                saveSubjectBtn.disabled = true;
                saveSubjectBtn.textContent = "Saving...";

                try {
                    if (!navigator.onLine && window.sortataskOffline?.createSubject) {
                        const created = await window.sortataskOffline.createSubject(name, colorTag);
                        const newOption = document.createElement("option");
                        newOption.value = created.localId;
                        newOption.textContent = created.name;
                        const createNewOption = subjectSelect.querySelector('option[value="__new__"]');
                        subjectSelect.insertBefore(newOption, createNewOption);
                        subjectSelect.value = created.localId;
                        previousValue = created.localId;
                        if (newSubjectName) newSubjectName.value = "";
                        if (inlineSubjectError) inlineSubjectError.textContent = "";
                        subjectDrawer.hidden = true;
                        return;
                    }
                    const createUrl = subjectDrawer.dataset.createUrl || "/Subject/CreateInline";
                    const response = await fetch(createUrl, {
                        method: "POST",
                        headers: { "Content-Type": "application/x-www-form-urlencoded" },
                        body: formData.toString()
                    });

                    if (!response.ok) {
                        const err = await response.json().catch(() => ({}));
                        throw new Error(err.message || "Could not create subject.");
                    }

                    const created = await response.json();
                    const newOption = document.createElement("option");
                    newOption.value = `${created.subjectId}`;
                    newOption.textContent = created.name;

                    const createNewOption = subjectSelect.querySelector('option[value="__new__"]');
                    subjectSelect.insertBefore(newOption, createNewOption);
                    subjectSelect.value = `${created.subjectId}`;
                    previousValue = `${created.subjectId}`;

                    if (newSubjectName) newSubjectName.value = "";
                    if (inlineSubjectError) inlineSubjectError.textContent = "";
                    subjectDrawer.hidden = true;
                } catch (error) {
                    if (inlineSubjectError) {
                        inlineSubjectError.textContent = error.message || "Could not create subject.";
                    }
                } finally {
                    saveSubjectBtn.disabled = false;
                    saveSubjectBtn.textContent = "Save Subject";
                }
            });
        }
    }
})();