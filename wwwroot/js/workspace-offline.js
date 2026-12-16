(() => {
    const userKey = "sortatask-offline-user";
    const databasePrefix = "sortatask-offline-";
    const bootstrap = document.getElementById("offline-user");
    const status = document.getElementById("sync-status");
    if (!bootstrap || !window.indexedDB) return;

    const userId = bootstrap.dataset.userId || localStorage.getItem(userKey);
    if (!userId) return;

    const databaseName = databasePrefix + userId;
    let database;
    let syncing = false;
    let syncRequested = false;

    const setStatus = message => { if (status) status.textContent = message; };
    const createId = () => crypto.randomUUID();
    const request = (storeName, mode, action) => new Promise((resolve, reject) => {
        const transaction = database.transaction(storeName, mode);
        const operation = action(transaction.objectStore(storeName));
        let result;
        operation.onsuccess = () => { result = operation.result; };
        operation.onerror = () => reject(operation.error);
        transaction.oncomplete = () => resolve(result);
        transaction.onerror = () => reject(transaction.error);
        transaction.onabort = () => reject(transaction.error);
    });
    const all = async store => {
        if (!database) database = await databasePromise;
        return request(store, "readonly", objectStore => objectStore.getAll());
    };
    const save = (store, record) => request(store, "readwrite", objectStore => objectStore.put(record));
    const remove = (store, key) => request(store, "readwrite", objectStore => objectStore.delete(key));
    const records = async () => {
        const [tasks, notes, subjects] = await Promise.all([all("tasks"), all("notes"), all("subjects")]);
        return { tasks, notes, subjects };
    };

    function openDatabase() {
        return new Promise((resolve, reject) => {
            const open = indexedDB.open(databaseName, 3);
            let settled = false;
            open.onupgradeneeded = () => {
                for (const name of ["tasks", "notes", "subjects"]) {
                    if (!open.result.objectStoreNames.contains(name)) {
                        open.result.createObjectStore(name, { keyPath: "localId" });
                    }
                }
            };
            open.onsuccess = () => {
                open.result.onversionchange = () => open.result.close();
                if (settled) {
                    open.result.close();
                    return;
                }
                settled = true;
                resolve(open.result);
            };
            open.onerror = () => {
                if (settled) return;
                settled = true;
                reject(open.error || new Error("Browser storage could not be opened."));
            };
            open.onblocked = () => {
                if (settled) return;
                settled = true;
                reject(new Error("Offline storage is locked by another SortaTask tab. Close other tabs and reload."));
            };
        });
    }

    async function fetchWithTimeout(url, options = {}) {
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 10000);
        try {
            return await fetch(url, { ...options, signal: controller.signal });
        } catch (error) {
            if (error.name === "AbortError") {
                throw new Error("The server took too long to respond. Your saved offline data is still available.");
            }
            throw error;
        } finally {
            clearTimeout(timeout);
        }
    }

    async function merge(store, remoteItems, normalize) {
        const localItems = await all(store);
        const byServerId = new Map(localItems.filter(item => item.serverId).map(item => [item.serverId, item]));
        const remoteIds = new Set(remoteItems.map(item => item.id));
        for (const remote of remoteItems) {
            const existing = byServerId.get(remote.id);
            if (!existing || !existing.dirty) await save(store, normalize(remote, existing));
        }
        for (const item of localItems) {
            if (item.serverId && !remoteIds.has(item.serverId) && !item.dirty) await remove(store, item.localId);
        }
    }

    async function refreshFromServer() {
        const [taskResponse, snapshotResponse] = await Promise.all([
            fetchWithTimeout("/api/tasks", { credentials: "same-origin" }),
            fetchWithTimeout("/api/offline/snapshot", { credentials: "same-origin" })
        ]);
        if (!taskResponse.ok) throw new Error("Task download failed (" + taskResponse.status + ").");
        if (!snapshotResponse.ok) throw new Error("Notes and subjects download failed (" + snapshotResponse.status + ").");
        const tasks = await taskResponse.json();
        const snapshot = await snapshotResponse.json();
        await merge("subjects", snapshot.subjects, (item, existing) => ({
            localId: existing?.localId || createId(), serverId: item.id, name: item.name,
            colorTag: item.colorTag || "#1e563a", dirty: false, deleted: false
        }));
        const { subjects } = await records();
        await merge("tasks", tasks, (item, existing) => ({
            localId: existing?.localId || createId(), serverId: item.id, title: item.title,
            description: item.description || "", dueDate: item.dueDate, priority: item.priority,
            subjectId: item.subjectId, subjectLocalId: subjects.find(subject => subject.serverId === item.subjectId)?.localId || null,
            isComplete: item.isComplete, isInbox: item.isInbox, createdAt: item.createdAt,
            dirty: false, deleted: false
        }));
        await merge("notes", snapshot.notes, (item, existing) => ({
            localId: existing?.localId || createId(), serverId: item.id, title: item.title,
            contents: item.contents, subjectId: item.subjectId,
            subjectLocalId: subjects.find(subject => subject.serverId === item.subjectId)?.localId || null,
            createdAt: item.createdAt, updatedAt: item.updatedAt, dirty: false, deleted: false
        }));
    }

    async function getToken() {
        const response = await fetchWithTimeout("/api/tasks/token", { credentials: "same-origin" });
        if (!response.ok) throw new Error("Could not prepare secure sync (" + response.status + ").");
        return (await response.json()).token;
    }

    async function postChanges(url, changes, serialize, store) {
        for (let start = 0; start < changes.length; start += 100) {
            const batch = changes.slice(start, start + 100);
            const response = await fetchWithTimeout(url, {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": await getToken() },
                body: JSON.stringify(batch.map(serialize))
            });
            if (!response.ok) throw new Error("Sync failed (" + response.status + "): " + await response.text());
            const result = await response.json();
            for (const acknowledgement of result.results || []) {
                const record = batch.find(item => item.localId === acknowledgement.localId);
                if (!record) continue;
                if (acknowledgement.conflict) {
                    record.serverId = null;
                    record.dirty = true;
                    record.conflict = acknowledgement.conflict;
                    await save(store, record);
                } else if (acknowledgement.deleted) {
                    await remove(store, record.localId);
                } else {
                    record.serverId = acknowledgement.serverId;
                    record.dirty = false;
                    record.conflict = null;
                    await save(store, record);
                }
            }
        }
    }

    async function sync() {
        if (syncing) {
            syncRequested = true;
            return;
        }
        if (!navigator.onLine || !database) {
            if (!navigator.onLine && database) await updateOfflineStatus();
            return;
        }
        syncing = true;
        try {
            await refreshFromServer();
            const { tasks, notes, subjects } = await records();
            const pendingSubjects = subjects.filter(item => item.dirty && !item.deleted);
            if (pendingSubjects.length) {
                await postChanges("/api/offline/subjects/sync", pendingSubjects, item => ({
                    localId: item.localId, serverId: item.serverId, name: item.name, colorTag: item.colorTag
                }), "subjects");
            }
            const latestSubjects = await all("subjects");
            const serverSubjectId = localId => latestSubjects.find(item => item.localId === localId)?.serverId || null;
            const pendingTasks = tasks.filter(item => item.dirty);
            if (pendingTasks.length) {
                await postChanges("/api/tasks/sync", pendingTasks, item => ({
                    localId: item.localId, serverId: item.serverId, deleted: item.deleted,
                    title: item.title, description: item.description, dueDate: item.dueDate,
                    priority: item.priority, subjectId: serverSubjectId(item.subjectLocalId) || item.subjectId,
                    isComplete: item.isComplete
                }), "tasks");
            }
            const pendingNotes = notes.filter(item => item.dirty);
            if (pendingNotes.length) {
                await postChanges("/api/offline/notes/sync", pendingNotes, item => ({
                    localId: item.localId, serverId: item.serverId, deleted: item.deleted,
                    title: item.title, contents: item.contents,
                    subjectId: serverSubjectId(item.subjectLocalId) || item.subjectId
                }), "notes");
            }
            const pendingSubjectDeletes = await all("subjects").then(items => items.filter(item => item.dirty && item.deleted));
            if (pendingSubjectDeletes.length) {
                await postChanges("/api/offline/subjects/sync", pendingSubjectDeletes, item => ({
                    localId: item.localId, serverId: item.serverId, deleted: true
                }), "subjects");
            }
            await refreshFromServer();
            await renderPage();
            const pending = (await records()).tasks.concat((await all("notes")), (await all("subjects"))).filter(item => item.dirty).length;
            setStatus(pending ? "Online — " + pending + " item(s) are waiting to sync." : "Online — everything is synced.");
            await prefetchMainPages();
        } catch (error) {
            setStatus(error.message + " Local changes are still saved on this device.");
        } finally {
            syncing = false;
            if (syncRequested) {
                syncRequested = false;
                if (navigator.onLine) void sync();
            }
        }
    }

    async function updateOfflineStatus() {
        const data = await records();
        const pending = [...data.tasks, ...data.notes, ...data.subjects].filter(item => item.dirty).length;
        setStatus("Offline — " + pending + " unsynced change(s) saved on this device.");
    }

    async function prefetchMainPages() {
        if (!navigator.onLine || !("serviceWorker" in navigator)) return;
        await Promise.race([
            navigator.serviceWorker.ready,
            new Promise(resolve => setTimeout(resolve, 3000))
        ]);
        if (!navigator.serviceWorker.controller) {
            await new Promise(resolve => {
                const timeout = setTimeout(resolve, 3000);
                navigator.serviceWorker.addEventListener("controllerchange", () => {
                    clearTimeout(timeout);
                    resolve();
                }, { once: true });
            });
        }
        if (!navigator.serviceWorker.controller) return;
        const data = await records();
        const prefetchKey = "sortatask-offline-prefetch-v3-" + userId;
        const subjectSignature = data.subjects.filter(item => item.serverId).map(item => item.serverId).sort((a, b) => a - b).join(",");
        const previousPrefetch = JSON.parse(localStorage.getItem(prefetchKey) || "null");
        if (previousPrefetch?.subjectSignature === subjectSignature && Date.now() - previousPrefetch.timestamp < 86400000) return;
        const paths = new Set([
            "/Home/Dashboard", "/Subject/Index", "/StudyTask/Index", "/StudyNotes/Index",
            "/Home/Inbox", "/Subject/Create", "/StudyTask/Create", "/StudyNotes/Create"
        ]);
        for (const subject of data.subjects) {
            if (subject.serverId) paths.add("/Subject/Details/" + subject.serverId);
        }
        const routes = [...paths];
        let complete = true;
        for (let start = 0; start < routes.length; start += 12) {
            await Promise.all(routes.slice(start, start + 12).map(async path => {
                try {
                    const response = await fetchWithTimeout(path, { credentials: "same-origin" });
                    if (!response.ok) {
                        complete = false;
                        console.warn("SortaTask could not cache offline page", path, response.status);
                    }
                } catch (error) {
                    complete = false;
                    console.warn("SortaTask could not cache offline page", path, error);
                }
            }));
        }
        if (complete) localStorage.setItem(prefetchKey, JSON.stringify({ subjectSignature, timestamp: Date.now() }));
    }

    function node(tag, text, className) {
        const item = document.createElement(tag);
        if (text !== undefined) item.textContent = text;
        if (className) item.className = className;
        return item;
    }

    function form(action, className) {
        const item = document.createElement("form");
        item.action = action;
        item.method = "post";
        if (className) item.className = className;
        const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
        if (token) {
            const input = document.createElement("input");
            input.type = "hidden";
            input.name = "__RequestVerificationToken";
            input.value = token;
            item.append(input);
        }
        return item;
    }

    function currentUrl() { return new URL(location.href); }
    function routeFor(store, record) {
        const paths = { tasks: "/StudyTask", notes: "/StudyNotes", subjects: "/Subject" };
        const path = paths[store];
        if (record.serverId) {
            return path + "/Edit/" + record.serverId + "?localId=" + encodeURIComponent(record.localId);
        }
        return path + "/Create?localId=" + encodeURIComponent(record.localId);
    }

    function makeTaskCard(task, subjects, includeDelete = true) {
        const subject = subjects.find(item => item.localId === task.subjectLocalId);
        const subjectName = subject?.name || "Inbox";
        const priority = (task.priority || "Medium").toLowerCase();
        const card = node("article", undefined, "task-item" + (task.isComplete ? " is-complete" : ""));
        card.dataset.search = [task.title, task.description, subjectName].join(" ");
        card.dataset.subject = subject ? String(subject.serverId || subject.localId) : "inbox";
        card.dataset.priority = priority;
        card.dataset.status = task.isComplete ? "complete" : "active";
        const toggle = form("/StudyTask/ToggleComplete/" + (task.serverId || 0), "complete-form");
        const localIdInput = document.createElement("input");
        localIdInput.type = "hidden";
        localIdInput.name = "localId";
        localIdInput.value = task.localId;
        toggle.append(localIdInput);
        const toggleButton = node("button", undefined, "complete-toggle");
        toggleButton.type = "submit";
        toggleButton.setAttribute("aria-label", task.isComplete ? "Mark " + task.title + " in progress" : "Mark " + task.title + " complete");
        toggleButton.append(node("span", "✓"));
        toggle.append(toggleButton);
        const content = node("div", undefined, "task-content");
        const titleLine = node("div", undefined, "task-title-line");
        titleLine.append(node("h3", task.title, "task-title"), node("span", task.isComplete ? "Completed" : "In progress", "status-chip"));
        content.append(titleLine);
        if (task.description) content.append(node("p", task.description, "task-description"));
        const details = node("div", undefined, "task-details");
        details.append(node("span", subjectName, "subject-chip"), node("span", (task.priority || "Medium") + " priority", "priority-chip priority-" + priority));
        if (task.dueDate) details.append(node("span", "Due " + new Date(task.dueDate).toLocaleDateString(undefined, { month: "short", day: "numeric" }), "due-date"));
        content.append(details);
        const actions = node("div", undefined, "task-actions");
        const edit = node("a", "Edit", "action-link");
        edit.href = routeFor("tasks", task);
        actions.append(edit);
        if (includeDelete) {
            const deleteForm = form("/StudyTask/Delete/" + (task.serverId || 0));
            deleteForm.dataset.confirmDelete = task.title;
            const localIdInput = document.createElement("input");
            localIdInput.type = "hidden";
            localIdInput.name = "localId";
            localIdInput.value = task.localId;
            deleteForm.append(localIdInput);
            const deleteButton = node("button", "Delete", "delete-button");
            deleteButton.type = "submit";
            deleteForm.append(deleteButton);
            actions.append(deleteForm);
        }
        card.append(toggle, content, actions);
        return card;
    }

    function makeNoteCard(note, subjects, includeDelete = true) {
        const subject = subjects.find(item => item.localId === note.subjectLocalId);
        const tagColor = subject?.colorTag || "#c46b18";
        const card = node("article", undefined, "note-paper-card");
        card.style.setProperty("--tag-color", tagColor);
        card.style.setProperty("--tag-glow", tagColor + "5c");
        card.dataset.search = [note.title, note.contents, subject?.name || "General"].join(" ");
        card.dataset.linked = subject ? "linked" : "general";
        const top = node("div", undefined, "note-card-top");
        const tag = node("div", undefined, "paper-tag-row");
        tag.append(node("span", subject?.name || "General", "paper-subject-tag"), node("span", undefined, "paper-hole"));
        top.append(tag, node("h3", note.title, "note-title"));
        const snippet = note.contents || "";
        top.append(node("p", snippet.length > 130 ? snippet.slice(0, 130) + "..." : snippet, "note-preview"));
        const bottom = node("div", undefined, "note-card-bottom");
        bottom.append(node("span", note.updatedAt ? new Date(note.updatedAt).toLocaleDateString(undefined, { month: "short", day: "2-digit", year: "numeric" }) : "Saved offline", "note-date"));
        const actions = node("div", undefined, "note-actions");
        const edit = node("a", "Edit", "action-link");
        edit.href = routeFor("notes", note);
        actions.append(edit);
        if (includeDelete) {
            const deleteForm = form("/StudyNotes/Delete/" + (note.serverId || 0));
            const localIdInput = document.createElement("input");
            localIdInput.type = "hidden";
            localIdInput.name = "localId";
            localIdInput.value = note.localId;
            deleteForm.append(localIdInput);
            deleteForm.dataset.confirmDelete = note.title;
            deleteForm.dataset.confirmType = "note";
            const deleteButton = node("button", "Delete", "delete-button");
            deleteButton.type = "submit";
            deleteForm.append(deleteButton);
            actions.append(deleteForm);
        }
        bottom.append(actions);
        card.append(top, bottom);
        return card;
    }

    function makeSubjectCard(subject, index) {
        const card = node("article", undefined, "notebook-card");
        card.style.setProperty("--cover-color", subject.colorTag || "#1e563a");
        card.dataset.search = subject.name;
        const top = node("div", undefined, "notebook-top-tag");
        top.append(node("span", "NOTEBOOK " + String(index + 1).padStart(2, "0")), node("span", "●"));
        const ribbon = node("div", undefined, "notebook-ribbon");
        ribbon.append(node("h3", subject.name, "subject-name"));
        const bottom = node("div", undefined, "notebook-bottom");
        bottom.append(node("span", undefined, "notebook-line"), node("span", undefined, "notebook-line"));
        const metadata = node("div", undefined, "notebook-meta");
        metadata.append(node("span", "Course " + (index + 1)));
        const actions = node("div", undefined, "notebook-actions");
        const edit = node("a", "Edit", "nb-btn");
        edit.href = routeFor("subjects", subject);
        actions.append(edit);
        const deleteForm = form("/Subject/Delete/" + (subject.serverId || 0));
        const localIdInput = document.createElement("input");
        localIdInput.type = "hidden";
        localIdInput.name = "localId";
        localIdInput.value = subject.localId;
        deleteForm.append(localIdInput);
        deleteForm.dataset.confirmDelete = subject.name;
        deleteForm.dataset.confirmType = "subject";
        const deleteButton = node("button", "Delete", "nb-btn nb-btn-del");
        deleteButton.type = "submit";
        deleteForm.append(deleteButton);
        actions.append(deleteForm);
        const open = node("a", "Open workspace", "nb-btn");
        open.href = subject.serverId ? "/Subject/Details/" + subject.serverId : "/Subject/Index?localId=" + encodeURIComponent(subject.localId);
        actions.prepend(open);
        metadata.append(actions);
        bottom.append(metadata);
        card.append(top, ribbon, bottom);
        return card;
    }

    function renderTaskIndex(tasks, subjects) {
        if (!/^\/StudyTask(?:\/Index)?\/?$/i.test(location.pathname)) return;
        const panel = document.querySelector(".study-task-page .directory-panel");
        if (!panel) return;
        let list = panel.querySelector("#task-list");
        if (!list) {
            list = node("div", undefined, "task-list");
            list.id = "task-list";
            panel.append(list);
        }
        panel.querySelector(".empty-state")?.remove();
        list.replaceChildren();
        const active = tasks.filter(item => !item.deleted);
        const subjectFilter = document.getElementById("subject-filter");
        if (subjectFilter) {
            const selectedSubject = subjectFilter.value;
            subjectFilter.replaceChildren(new Option("All subjects", "all"), new Option("Inbox", "inbox"));
            for (const subject of subjects.filter(item => !item.deleted)) {
                subjectFilter.append(new Option(subject.name, String(subject.serverId || subject.localId)));
            }
            subjectFilter.value = [...subjectFilter.options].some(option => option.value === selectedSubject) ? selectedSubject : "all";
        }
        for (const task of active) list.append(makeTaskCard(task, subjects));
        if (!active.length) list.append(node("p", "No tasks saved yet."));
        const count = document.getElementById("task-result-count");
        if (count) count.textContent = String(active.length);
        const stats = panel.closest(".workspace-split")?.querySelectorAll(".stat-box .stat-value-row strong");
        if (stats?.length >= 3) {
            stats[0].textContent = String(active.length);
            stats[1].textContent = String(active.filter(item => !item.isComplete).length);
            stats[2].textContent = String(active.filter(item => item.isComplete).length);
        }
    }

    function renderNoteIndex(notes, subjects) {
        if (!/^\/StudyNotes(?:\/Index)?\/?$/i.test(location.pathname)) return;
        const panel = document.querySelector(".study-notes-page .directory-panel");
        if (!panel) return;
        let list = panel.querySelector("#notes-list");
        if (!list) {
            list = node("div", undefined, "cards-flow-grid");
            list.id = "notes-list";
            panel.append(list);
        }
        panel.querySelector(".empty-state")?.remove();
        list.replaceChildren();
        const active = notes.filter(item => !item.deleted);
        for (const note of active) list.append(makeNoteCard(note, subjects));
        if (!active.length) list.append(node("p", "No study notes saved yet."));
        const count = document.getElementById("note-result-count");
        if (count) count.textContent = String(active.length);
    }

    function renderSubjectIndex(subjects) {
        if (!/^\/Subject(?:\/Index)?\/?$/i.test(location.pathname)) return;
        const panel = document.querySelector(".subject-desk .directory-panel");
        if (!panel) return;
        let list = panel.querySelector("#subject-grid");
        if (!list) {
            list = node("div", undefined, "cards-flow-grid");
            list.id = "subject-grid";
            panel.append(list);
        }
        panel.querySelector(".empty-state")?.remove();
        list.replaceChildren();
        const active = subjects.filter(item => !item.deleted);
        active.forEach((subject, index) => list.append(makeSubjectCard(subject, index)));
        if (!active.length) list.append(node("p", "No subjects saved yet."));
        const count = document.getElementById("subject-result-count");
        if (count) count.textContent = String(active.length);
        const localId = currentUrl().searchParams.get("localId");
        const localSubject = active.find(subject => subject.localId === localId);
        if (localSubject) renderLocalSubjectWorkspace(localSubject, panel);
    }

    function renderLocalSubjectWorkspace(subject, panel) {
        document.body.classList.remove("subject-page");
        document.body.classList.add("subject-workspace-page", "study-task-page");
        const oldDesk = document.querySelector(".subject-desk");
        if (!oldDesk) return;

        const workspace = node("div", undefined, "study-desk subject-workspace local-subject-workspace");
        workspace.style.setProperty("--subject-color", subject.colorTag || "#315d49");
        const header = node("header", undefined, "desk-header");
        const wordmark = node("a", undefined, "wordmark");
        wordmark.href = "/Home/Dashboard";
        wordmark.setAttribute("aria-label", "SortaTask dashboard");
        wordmark.append(document.createTextNode("sorta"), node("span", "task"), node("i", "."));
        const nav = node("nav", undefined, "desk-nav");
        nav.setAttribute("aria-label", "Main navigation");
        for (const [label, href] of [["Dashboard", "/Home/Dashboard"], ["Subjects", "/Subject/Index"], ["My Tasks", "/StudyTask/Index"], ["My Notes", "/StudyNotes/Index"], ["Inbox", "/Home/Inbox"]]) {
            const link = node("a", label, "nav-link" + (label === "Subjects" ? " is-current" : ""));
            link.href = href;
            if (label === "Subjects") link.setAttribute("aria-current", "page");
            nav.append(link);
        }
        const headerTask = node("a", "New task", "new-task-button");
        headerTask.href = "/StudyTask/Create?subjectLocalId=" + encodeURIComponent(subject.localId);
        header.append(wordmark, nav, headerTask);
        const main = node("main");
        workspace.append(header, main);

        const data = localSubjectData;
        const tasks = data.tasks.filter(item => !item.deleted && item.subjectLocalId === subject.localId);
        const notes = data.notes.filter(item => !item.deleted && item.subjectLocalId === subject.localId);
        const intro = node("section", undefined, "subject-workspace-intro");
        const introCopy = node("div");
        const back = node("a", "← Dashboard", "back-link");
        back.href = "/Home/Dashboard";
        introCopy.append(back, node("p", "SUBJECT WORKSPACE", "eyebrow"), node("h1", subject.name), node("p", "Your tasks and notes for this subject, together.", "intro-copy"));
        const introActions = node("div", undefined, "local-subject-actions");
        const deleteSubject = form("/Subject/Delete/" + (subject.serverId || 0));
        const subjectId = document.createElement("input");
        subjectId.type = "hidden";
        subjectId.name = "localId";
        subjectId.value = subject.localId;
        deleteSubject.append(subjectId);
        deleteSubject.dataset.confirmDelete = subject.name;
        deleteSubject.dataset.confirmType = "subject";
        const deleteButton = node("button", "Delete subject", "delete-button");
        deleteButton.type = "submit";
        deleteSubject.append(deleteButton);
        const newNote = node("a", "+ New note", "new-note-button");
        newNote.href = "/StudyNotes/Create?subjectLocalId=" + encodeURIComponent(subject.localId);
        introActions.append(newNote, deleteSubject);
        intro.append(introCopy, introActions);
        main.append(intro);

        const stats = node("section", undefined, "overview-grid subject-workspace-stats");
        const inProgress = tasks.filter(task => !task.isComplete).length;
        for (const [label, value, note, total] of [["ALL TASKS", tasks.length, "in this subject", true], ["IN PROGRESS", inProgress, "ready for your focus", false], ["STUDY NOTES", notes.length, "saved for this subject", false]]) {
            const card = node("div", undefined, "overview-card" + (total ? " overview-total" : ""));
            card.append(node("span", label, "overview-label"), node("strong", String(value)), node("span", note, "overview-note"));
            stats.append(card);
        }
        main.append(stats);

        const columns = node("div", undefined, "subject-workspace-columns");
        const taskSection = node("section", undefined, "task-panel workspace-list-panel");
        taskSection.setAttribute("aria-labelledby", "subject-tasks-title");
        const taskHeading = node("div", undefined, "panel-heading");
        const taskTitle = node("div");
        taskTitle.append(node("p", "YOUR PLAN", "eyebrow panel-eyebrow"), node("h2", "Tasks"));
        taskHeading.append(taskTitle, node("span", tasks.length + " total", "result-count"));
        taskSection.append(taskHeading);
        if (tasks.length) {
            const taskList = node("div", undefined, "subject-task-list");
            for (const task of tasks) {
                const row = node("article", undefined, "subject-task-item" + (task.isComplete ? " is-complete" : ""));
                const toggle = form("/StudyTask/ToggleComplete/" + (task.serverId || 0), "complete-form");
                const taskId = document.createElement("input");
                taskId.type = "hidden";
                taskId.name = "localId";
                taskId.value = task.localId;
                toggle.append(taskId);
                const toggleButton = node("button", undefined, "complete-toggle");
                toggleButton.type = "submit";
                toggleButton.setAttribute("aria-label", task.isComplete ? "Mark " + task.title + " in progress" : "Mark " + task.title + " complete");
                toggleButton.append(node("span", "✓"));
                toggle.append(toggleButton);
                const content = node("div", undefined, "subject-task-content");
                content.append(node("h3", task.title));
                if (task.description) content.append(node("p", task.description));
                content.append(node("span", (task.isComplete ? "Completed" : "In progress") + " · " + (task.priority || "Medium") + " priority", "subject-task-meta"));
                const edit = node("a", "Edit", "action-link");
                edit.href = routeFor("tasks", task);
                row.append(toggle, content, edit);
                taskList.append(row);
            }
            taskSection.append(taskList);
        } else {
            const empty = node("div", undefined, "workspace-empty");
            empty.append(node("p", "No tasks for this subject yet."));
            const addTask = node("a", "Add a task →");
            addTask.href = "/StudyTask/Create?subjectLocalId=" + encodeURIComponent(subject.localId);
            empty.append(addTask);
            taskSection.append(empty);
        }
        columns.append(taskSection);

        const noteSection = node("section", undefined, "task-panel workspace-list-panel");
        noteSection.setAttribute("aria-labelledby", "subject-notes-title");
        const noteHeading = node("div", undefined, "panel-heading");
        const noteTitle = node("div");
        noteTitle.append(node("p", "YOUR REFERENCE", "eyebrow panel-eyebrow"), node("h2", "Notes"));
        noteHeading.append(noteTitle, node("span", notes.length + " total", "result-count"));
        noteSection.append(noteHeading);
        if (notes.length) {
            const noteList = node("div", undefined, "subject-note-list");
            for (const note of notes) {
                const row = node("article", undefined, "subject-note-item");
                row.style.setProperty("--note-color", subject.colorTag || "#315d49");
                const content = node("div", undefined, "subject-note-content");
                content.append(node("span", "UPDATED " + (note.updatedAt ? new Date(note.updatedAt).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" }) : "Saved offline"), "subject-note-date"));
                content.append(node("h3", note.title));
                const snippet = note.contents || "";
                content.append(node("p", snippet.length > 180 ? snippet.slice(0, 180) + "…" : snippet));
                const actions = node("div", undefined, "subject-note-actions");
                const edit = node("a", "Edit →", "action-link");
                edit.href = routeFor("notes", note);
                const deleteNote = form("/StudyNotes/Delete/" + (note.serverId || 0));
                const noteId = document.createElement("input");
                noteId.type = "hidden";
                noteId.name = "localId";
                noteId.value = note.localId;
                deleteNote.append(noteId);
                deleteNote.dataset.confirmDelete = note.title;
                deleteNote.dataset.confirmType = "note";
                const deleteNoteButton = node("button", "Delete", "delete-button");
                deleteNoteButton.type = "submit";
                deleteNote.append(deleteNoteButton);
                actions.append(edit, deleteNote);
                row.append(content, actions);
                noteList.append(row);
            }
            noteSection.append(noteList);
        } else {
            const empty = node("div", undefined, "workspace-empty");
            empty.append(node("p", "No notes for this subject yet."));
            const addNote = node("a", "Add a note →");
            addNote.href = "/StudyNotes/Create?subjectLocalId=" + encodeURIComponent(subject.localId);
            empty.append(addNote);
            noteSection.append(empty);
        }
        columns.append(noteSection);
        main.append(columns);
        oldDesk.replaceWith(workspace);
    }

    let localSubjectData = { tasks: [], notes: [], subjects: [] };

    function renderDashboard(data) {
        if (!/^\/Home\/Dashboard\/?$/i.test(location.pathname)) return;
        const desk = document.querySelector(".dashboard-desk");
        if (!desk) return;
        const tasks = data.tasks.filter(item => !item.deleted);
        const notes = data.notes.filter(item => !item.deleted);
        const subjects = data.subjects.filter(item => !item.deleted);
        const overview = desk.querySelectorAll(".dashboard-overview .overview-card strong");
        if (overview.length >= 3) {
            overview[0].textContent = String(tasks.length);
            overview[1].textContent = String(notes.length);
            overview[2].textContent = String(subjects.length);
        }
        const section = desk.querySelector(".dashboard-subjects");
        if (!section) return;
        let grid = section.querySelector(".dashboard-subject-grid");
        if (!grid) {
            grid = node("div", undefined, "dashboard-subject-grid");
            section.append(grid);
        }
        section.querySelector(".subject-empty-state")?.remove();
        grid.replaceChildren();
        subjects.forEach((subject, index) => {
            const tile = node("a", undefined, "subject-tile");
            tile.href = subject.serverId ? "/Subject/Details/" + subject.serverId : "/Subject/Index?localId=" + encodeURIComponent(subject.localId);
            tile.style.setProperty("--subject-color", subject.colorTag || "#315d49");
            tile.append(node("span", "● SUBJECT", "subject-tile-top"), node("strong", subject.name));
            const subjectTasks = tasks.filter(item => item.subjectLocalId === subject.localId).length;
            const subjectNotes = notes.filter(item => item.subjectLocalId === subject.localId).length;
            tile.append(node("span", subjectTasks + " task(s) · " + subjectNotes + " note(s)", "subject-tile-counts"));
            tile.append(node("span", "Open workspace →", "subject-tile-open"));
            grid.append(tile);
        });
        if (!subjects.length) grid.append(node("p", "No subjects saved yet."));
        const subjectSelect = desk.querySelector('form.quick-add-form select[name="subjectId"]');
        if (subjectSelect) populateSubjectSelect(subjectSelect, subjects);
    }

    function renderInbox(data) {
        if (!document.querySelector(".inbox-desk")) return;
        for (const [store, headingId] of [["tasks", "inbox-tasks"], ["notes", "inbox-notes"]]) {
            const list = document.getElementById(headingId);
            if (!list) continue;
            list.replaceChildren();
            const items = data[store].filter(item => !item.deleted && !item.subjectLocalId && !item.subjectId);
            const count = document.getElementById(store === "tasks" ? "inbox-tasks-count" : "inbox-notes-count");
            if (count) count.textContent = items.length + " " + (store === "tasks" ? "task" : "note") + (items.length === 1 ? "" : "s");
            for (const item of items) {
                const row = node("article", undefined, "inbox-entry" + (store === "notes" ? " inbox-note-entry" : ""));
                row.append(node("span", undefined, "inbox-entry-marker"));
                const content = node("div", undefined, "inbox-entry-content");
                const titleLine = node("div", undefined, "inbox-entry-title");
                titleLine.append(node("h3", item.title));
                if (store === "tasks") titleLine.append(node("span", (item.priority || "Medium") + " priority", "inbox-priority priority-" + (item.priority || "Medium").toLowerCase()));
                content.append(titleLine);
                const detail = store === "tasks" ? item.description : item.contents;
                if (detail) content.append(node("p", detail.length > 150 ? detail.slice(0, 150) + "…" : detail, "inbox-entry-preview"));
                const metadata = node("div", undefined, "inbox-entry-meta");
                metadata.append(node("span", store === "tasks" ? "Task" : "Note"));
                if (store === "notes" && item.updatedAt) metadata.append(node("span", "Updated " + new Date(item.updatedAt).toLocaleDateString(undefined, { month: "short", day: "numeric" })));
                if (store === "tasks" && item.dueDate) metadata.append(node("span", "Due " + new Date(item.dueDate).toLocaleDateString(undefined, { month: "short", day: "numeric" })));
                content.append(metadata);
                row.append(content);
                const actions = node("div", undefined, "inbox-entry-actions");
                const edit = node("a", "Edit", "inbox-edit-link");
                edit.href = routeFor(store, item);
                actions.append(edit);
                const assignForm = form("/Home/AssignSubject", "inbox-assign-form");
                const type = document.createElement("input");
                type.type = "hidden";
                type.name = "itemType";
                type.value = store === "tasks" ? "Task" : "Note";
                const idInput = document.createElement("input");
                idInput.type = "hidden";
                idInput.name = "itemId";
                idInput.value = String(item.serverId || 0);
                const localIdInput = document.createElement("input");
                localIdInput.type = "hidden";
                localIdInput.name = "localId";
                localIdInput.value = item.localId;
                const select = document.createElement("select");
                select.name = "subjectId";
                select.required = true;
                select.setAttribute("aria-label", "Assign " + (store === "tasks" ? "task" : "note") + " to a subject");
                select.append(new Option("Move to subject", ""));
                for (const subject of data.subjects.filter(value => !value.deleted)) {
                    select.append(new Option(subject.name, String(subject.serverId || subject.localId)));
                }
                const button = node("button", "Assign");
                button.type = "submit";
                assignForm.append(type, idInput, localIdInput, select, button);
                actions.append(assignForm);
                row.append(actions);
                list.append(row);
            }
            if (!items.length) {
                const empty = node("div", undefined, "inbox-empty");
                empty.append(node("span", store === "tasks" ? "✓" : "✎"));
                empty.append(node("strong", store === "tasks" ? "All caught up." : "No loose notes."));
                empty.append(node("p", store === "tasks" ? "Tasks without a subject will appear here." : "General notes waiting for a subject will appear here."));
                list.append(empty);
            }
        }
    }

    function populateSubjectSelect(select, subjects) {
        const selected = select.value;
        const selectedSubject = subjects.find(item => item.localId === selected || String(item.serverId) === selected);
        const hasCreate = [...select.options].some(option => option.value === "__new__");
        const blank = new Option("Inbox · No subject", "");
        select.replaceChildren(blank);
        for (const subject of subjects.filter(item => !item.deleted)) {
            select.append(new Option(subject.name, String(subject.serverId || subject.localId)));
        }
        if (hasCreate) select.append(new Option("+ Create a new subject...", "__new__"));
        select.value = selectedSubject ? String(selectedSubject.serverId || selectedSubject.localId) : selected;
    }

    async function populateEditor(data) {
        const path = location.pathname;
        const match = path.match(/^\/(StudyTask|StudyNotes|Subject)\/(?:Create|Edit)(?:\/(\d+))?\/?$/i);
        if (!match) return;
        const store = { StudyTask: "tasks", StudyNotes: "notes", Subject: "subjects" }[match[1]];
        const localId = currentUrl().searchParams.get("localId");
        const serverId = Number(match[2]) || 0;
        const editor = document.querySelector("form");
        if (!editor) return;
        editor.querySelectorAll('select[name="SubjectId"]').forEach(select => populateSubjectSelect(select, data.subjects));
        const linkedSubjectId = currentUrl().searchParams.get("subjectLocalId");
        if (!localId && linkedSubjectId) {
            editor.querySelectorAll('select[name="SubjectId"]').forEach(select => { select.value = linkedSubjectId; });
        }
        let record = localId ? [...data.tasks, ...data.notes, ...data.subjects].find(item => item.localId === localId) : null;
        if (!record && serverId) record = data[store].find(item => item.serverId === serverId);
        if (!record) return;
        let localIdInput = editor.querySelector('input[name="localId"]');
        if (!localIdInput) {
            localIdInput = document.createElement("input");
            localIdInput.type = "hidden";
            localIdInput.name = "localId";
            editor.append(localIdInput);
        }
        localIdInput.value = record.localId;
        if (localId && !serverId) {
            const editorAction = new URL(editor.action || location.href, location.href);
            editorAction.searchParams.set("localId", record.localId);
            editor.action = editorAction.toString();
        }
        const set = (name, value) => {
            const input = editor.querySelector('[name="' + name + '"]');
            if (input && value != null) input.value = value;
        };
        if (store === "tasks") {
            set("Title", record.title);
            set("Description", record.description || "");
            if (record.dueDate) {
                const dueDate = new Date(record.dueDate);
                dueDate.setMinutes(dueDate.getMinutes() - dueDate.getTimezoneOffset());
                set("DueDate", dueDate.toISOString().slice(0, 16));
            } else {
                set("DueDate", "");
            }
            set("Priority", record.priority || "Medium");
            const subject = data.subjects.find(item => item.localId === record.subjectLocalId);
            set("SubjectId", subject ? String(subject.serverId || subject.localId) : "");
        } else if (store === "notes") {
            set("Title", record.title);
            set("Contents", record.contents);
            const subject = data.subjects.find(item => item.localId === record.subjectLocalId);
            set("SubjectId", subject ? String(subject.serverId || subject.localId) : "");
        } else {
            set("Name", record.name);
            set("ColorTag", record.colorTag || "#1e563a");
        }
        if (localId) {
            const heading = document.querySelector(".quick-headtitle h1");
            if (heading) heading.textContent = "Edit " + ({ tasks: "Task", notes: "Study Note", subjects: "Subject" }[store]);
        }
    }

    function renderSubjectDetails(data) {
        const page = document.querySelector(".subject-workspace");
        if (!page) return;
        const pathId = Number(location.pathname.match(/\/Subject\/Details\/(\d+)/i)?.[1]) || 0;
        const subject = data.subjects.find(item => item.serverId === pathId);
        if (!subject) return;
        const tasks = data.tasks.filter(item => !item.deleted && item.subjectLocalId === subject.localId);
        const notes = data.notes.filter(item => !item.deleted && item.subjectLocalId === subject.localId);
        const title = page.querySelector(".subject-workspace-intro h1");
        if (title) title.textContent = subject.name;
        const stats = page.querySelectorAll(".subject-workspace-stats .overview-card strong");
        if (stats.length >= 3) {
            stats[0].textContent = String(tasks.length);
            stats[1].textContent = String(tasks.filter(item => !item.isComplete).length);
            stats[2].textContent = String(notes.length);
        }
        const taskSection = page.querySelector('[aria-labelledby="subject-tasks-title"]');
        let taskList = taskSection?.querySelector(".subject-task-list");
        if (taskSection && !taskList) {
            taskSection.querySelector(".workspace-empty")?.remove();
            taskList = node("div", undefined, "subject-task-list");
            taskSection.append(taskList);
        }
        if (taskList) {
            taskList.replaceChildren();
            for (const task of tasks) taskList.append(makeTaskCard(task, data.subjects));
            if (!tasks.length) taskList.append(node("p", "No tasks for this subject yet."));
        }
        const noteSection = page.querySelector('[aria-labelledby="subject-notes-title"]');
        let noteList = noteSection?.querySelector(".subject-note-list");
        if (noteSection && !noteList) {
            noteSection.querySelector(".workspace-empty")?.remove();
            noteList = node("div", undefined, "subject-note-list");
            noteSection.append(noteList);
        }
        if (noteList) {
            noteList.replaceChildren();
            for (const note of notes) {
                const card = node("article", undefined, "subject-note-item");
                const content = node("div", undefined, "subject-note-content");
                content.append(node("span", note.updatedAt ? "Updated " + new Date(note.updatedAt).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" }) : "Saved offline", "subject-note-date"));
                content.append(node("h3", note.title));
                const snippet = note.contents || "";
                content.append(node("p", snippet.length > 180 ? snippet.slice(0, 180) + "…" : snippet));
                const edit = node("a", "Edit", "action-link");
                edit.href = routeFor("notes", note);
                card.append(content, edit);
                noteList.append(card);
            }
            if (!notes.length) noteList.append(node("p", "No notes for this subject yet."));
        }
    }

    async function renderPage() {
        const data = await records();
        localSubjectData = data;
        renderDashboard(data);
        renderTaskIndex(data.tasks, data.subjects);
        renderNoteIndex(data.notes, data.subjects);
        renderSubjectIndex(data.subjects);
        renderInbox(data);
        renderSubjectDetails(data);
        await populateEditor(data);
        document.dispatchEvent(new Event("sortatask:workspace-updated"));
    }

    const databasePromise = openDatabase();
    window.sortataskOffline = {
        createSubject: async (name, colorTag) => {
            database = await databasePromise;
            const cleanName = name.trim();
            const current = await all("subjects");
            if (!cleanName || cleanName.length > 100) throw new Error("Subject names must be between 1 and 100 characters.");
            if (current.some(item => item.name.toLocaleLowerCase() === cleanName.toLocaleLowerCase())) {
                throw new Error("A subject with this name already exists.");
            }
            const subject = { localId: createId(), serverId: null, dirty: true, deleted: false, name: cleanName, colorTag };
            await save("subjects", subject);
            await renderPage();
            setStatus("Subject saved on this device. It will sync when you reconnect.");
            if (navigator.onLine) void sync();
            return subject;
        }
    };

    function subjectLocalId(value, subjects) {
        if (!value) return null;
        return subjects.find(item => item.localId === value || String(item.serverId) === value)?.localId || null;
    }

    async function handleOfflineSubmit(event) {
        const target = event.target;
        if (!(target instanceof HTMLFormElement)) return;
        const action = new URL(target.action || location.href, location.href);
        const path = action.pathname.replace(/\/$/, "");
        const data = new FormData(target);
        const snapshot = await records();

        if (/\/Account\/Logout$/i.test(path)) return;
        if (/\/Home\/QuickAdd$/i.test(path)) {
            event.preventDefault();
            const type = String(data.get("itemType") || "Task");
            const title = String(data.get("title") || "").trim();
            if (!title) return;
            const subjectId = subjectLocalId(String(data.get("subjectId") || ""), snapshot.subjects);
            if (type.toLowerCase() === "note") {
                await save("notes", { localId: createId(), serverId: null, dirty: true, deleted: false, title, contents: title, subjectLocalId: subjectId, subjectId: null, createdAt: new Date().toISOString(), updatedAt: new Date().toISOString() });
            } else {
                await save("tasks", { localId: createId(), serverId: null, dirty: true, deleted: false, title, description: "", dueDate: null, priority: "Medium", subjectLocalId: subjectId, subjectId: null, isComplete: false, isInbox: !subjectId, createdAt: new Date().toISOString() });
            }
            const titleInput = document.querySelector('.quick-add-form input[name="title"]');
            if (titleInput) titleInput.value = "";
            await renderPage();
            setStatus("Saved on this device. It will sync when you reconnect.");
            if (navigator.onLine) void sync();
            return;
        }
        if (/\/Home\/AssignSubject$/i.test(path)) {
            event.preventDefault();
            const type = String(data.get("itemType") || "").toLowerCase();
            const store = type === "task" ? "tasks" : type === "note" ? "notes" : null;
            const item = store && snapshot[store].find(value =>
                value.localId === String(data.get("localId") || "")
                || value.serverId === Number(data.get("itemId")));
            const subjectId = subjectLocalId(String(data.get("subjectId") || ""), snapshot.subjects);
            if (!item || !subjectId) {
                setStatus("Choose an item and subject to assign it offline.");
                return;
            }
            item.subjectLocalId = subjectId;
            item.subjectId = null;
            item.isInbox = false;
            item.dirty = true;
            await save(store, item);
            await renderPage();
            setStatus("Saved on this device. This assignment will sync when you reconnect.");
            if (navigator.onLine) void sync();
            return;
        }
        const toggle = path.match(/\/StudyTask\/ToggleComplete\/(\d+)/i);
        if (toggle) {
            event.preventDefault();
            const localId = String(data.get("localId") || "");
            const item = snapshot.tasks.find(value => value.localId === localId || value.serverId === Number(toggle[1]));
            if (item) {
                item.isComplete = !item.isComplete;
                item.dirty = true;
                await save("tasks", item);
                await renderPage();
                setStatus("Saved on this device. This change will sync when you reconnect.");
                if (navigator.onLine) void sync();
            }
            return;
        }
        const taskDelete = path.match(/\/StudyTask\/Delete\/(\d+)/i);
        const noteDelete = path.match(/\/StudyNotes\/Delete\/(\d+)/i);
        if (taskDelete || noteDelete) {
            event.preventDefault();
            const store = taskDelete ? "tasks" : "notes";
            const id = Number((taskDelete || noteDelete)[1]);
            const localId = String(data.get("localId") || "");
            const item = snapshot[store].find(value => value.localId === localId || value.serverId === id);
            if (item) {
                if (item.serverId) {
                    item.deleted = true;
                    item.dirty = true;
                    await save(store, item);
                } else {
                    await remove(store, item.localId);
                }
                await renderPage();
                setStatus("Deleted on this device. This change will sync when you reconnect.");
                if (navigator.onLine) void sync();
            }
            return;
        }
        const subjectDelete = path.match(/\/Subject\/Delete\/(\d+)/i);
        if (subjectDelete) {
            event.preventDefault();
            const localId = String(data.get("localId") || "");
            const subject = snapshot.subjects.find(item => item.localId === localId || item.serverId === Number(subjectDelete[1]));
            if (!subject) return;
            const currentSubjectId = Number(currentUrl().pathname.match(/\/Subject\/Details\/(\d+)/i)?.[1]) || 0;
            const wasViewingSubject = currentUrl().searchParams.get("localId") === subject.localId || currentSubjectId === subject.serverId;
            for (const store of ["tasks", "notes"]) {
                for (const item of snapshot[store].filter(value => value.subjectLocalId === subject.localId)) {
                    item.subjectLocalId = null;
                    item.subjectId = null;
                    item.isInbox = store === "tasks";
                    item.dirty = true;
                    await save(store, item);
                }
            }
            if (subject.serverId) {
                subject.deleted = true;
                subject.dirty = true;
                await save("subjects", subject);
            } else {
                await remove("subjects", subject.localId);
            }
            await renderPage();
            setStatus("Subject deleted on this device. The change will sync when you reconnect.");
            if (navigator.onLine) void sync();
            if (wasViewingSubject) location.assign("/Subject/Index");
            return;
        }

        const routeLocalId = action.searchParams.get("localId");
        const localId = routeLocalId || String(data.get("localId") || "");
        const match = path.match(/^\/(StudyTask|StudyNotes|Subject)\/(Create|Edit)(?:\/(\d+))?$/i);
        if (!match) return;
        event.preventDefault();
        const store = { StudyTask: "tasks", StudyNotes: "notes", Subject: "subjects" }[match[1]];
        const serverId = Number(match[3]) || 0;
        let record = localId
            ? snapshot[store].find(item => item.localId === localId)
            : snapshot[store].find(item => item.serverId === serverId);
        const isNew = match[2] === "Create" && !localId && !serverId;
        if (!record && !isNew) {
            setStatus("This item is not available for offline editing. Reconnect and try again.");
            return;
        }
        if (!record) record = { localId: createId(), serverId: null, dirty: true, deleted: false };
        const get = name => String(data.get(name) || "");
        if (get("SubjectId") === "__new__") {
            setStatus("Create the subject first, then link it to this item.");
            return;
        }
        if (store === "tasks") {
            record.title = get("Title").trim();
            record.description = get("Description");
            const dueDate = get("DueDate");
            record.dueDate = dueDate ? new Date(dueDate).toISOString() : null;
            record.priority = get("Priority") || "Medium";
            record.subjectLocalId = subjectLocalId(get("SubjectId"), snapshot.subjects);
            record.subjectId = null;
            record.isComplete = record.isComplete || false;
            record.isInbox = !record.subjectLocalId;
        } else if (store === "notes") {
            record.title = get("Title").trim();
            record.contents = get("Contents");
            record.subjectLocalId = subjectLocalId(get("SubjectId"), snapshot.subjects);
            record.subjectId = null;
            record.createdAt = record.createdAt || new Date().toISOString();
            record.updatedAt = new Date().toISOString();
        } else {
            record.name = get("Name").trim();
            record.colorTag = get("ColorTag") || "#1e563a";
        }
        if (!record.title && store !== "subjects" || !record.name && store === "subjects") {
            setStatus("Add a title before saving.");
            return;
        }
        record.dirty = true;
        record.deleted = false;
        await save(store, record);
        const paths = { tasks: "/StudyTask/Index", notes: "/StudyNotes/Index", subjects: "/Subject/Index" };
        setStatus(isNew ? "Saved on this device." : "Changes saved on this device.");
        location.assign(paths[store]);
    }

    function shouldHandleOffline(formElement) {
        const action = new URL(formElement.action || location.href, location.href);
        const path = action.pathname.replace(/\/$/, "");
        if (action.searchParams.has("localId")) return true;
        return /\/Home\/(QuickAdd|AssignSubject)$/i.test(path)
            || /\/StudyTask\/(ToggleComplete|Delete)\/\d+$/i.test(path)
            || /\/StudyNotes\/Delete\/\d+$/i.test(path)
            || /\/Subject\/Delete\/\d+$/i.test(path)
            || /^\/(StudyTask|StudyNotes|Subject)\/(Create|Edit)(\/\d+)?$/i.test(path);
    }

    async function initialize() {
        document.addEventListener("submit", event => {
            if (!(event.target instanceof HTMLFormElement)) return;
            const target = event.target;
            if (target.matches("form[data-confirm-delete]") && target.dataset.confirmed !== "true") return;
            const action = new URL(target.action || location.href, location.href);
            const path = action.pathname.replace(/\/$/, "");
            if (!shouldHandleOffline(target)) return;
            event.preventDefault();
            event.stopPropagation();
            handleOfflineSubmit(event).catch(error => {
                console.error("SortaTask could not save this offline change.", error);
                setStatus("Could not save this change offline: " + error.message);
            });
        }, true);
        window.addEventListener("online", sync);
        window.addEventListener("sortatask:logout", () => database?.close());
        setStatus("Opening saved workspace…");
        localStorage.setItem(userKey, userId);
        database = await databasePromise;
        await renderPage();
        if (navigator.onLine) {
            void prefetchMainPages();
            void sync();
        } else {
            await updateOfflineStatus();
        }
    }

    initialize().catch(error => {
        console.error("SortaTask offline workspace could not be opened.", error);
        setStatus("Offline storage could not be opened: " + error.message);
    });
})();
