(() => {
    const userKey = "sortatask-offline-user";
    const databasePrefix = "sortatask-offline-";
    const bootstrap = document.getElementById("offline-user");
    const status = document.getElementById("sync-status");
    const page = document.getElementById("workspace");
    if (!bootstrap && !page) return;

    let userId = bootstrap?.dataset.userId || localStorage.getItem(userKey);
    let db;
    let syncing = false;

    const setStatus = message => { if (status) status.textContent = message; };
    const id = () => crypto.randomUUID();
    const fetchWithTimeout = async (url, options = {}) => {
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 10000);
        try {
            return await fetch(url, { ...options, signal: controller.signal });
        } catch (error) {
            if (error.name === "AbortError") throw new Error("The server took too long to respond. Your saved offline data is still available.");
            throw error;
        } finally {
            clearTimeout(timeout);
        }
    };
    const all = store => run(store, "readonly", objectStore => objectStore.getAll());
    const save = (store, record) => run(store, "readwrite", objectStore => objectStore.put(record));
    const remove = (store, key) => run(store, "readwrite", objectStore => objectStore.delete(key));

    function run(storeName, mode, action) {
        return new Promise((resolve, reject) => {
            const tx = db.transaction(storeName, mode);
            const request = action(tx.objectStore(storeName));
            let result;
            request.onsuccess = () => { result = request.result; };
            request.onerror = () => reject(request.error);
            tx.oncomplete = () => resolve(result);
            tx.onerror = () => reject(tx.error);
            tx.onabort = () => reject(tx.error);
        });
    }

    function openDatabase() {
        return new Promise((resolve, reject) => {
            const request = indexedDB.open(databasePrefix + userId, 3);
            let settled = false;
            request.onupgradeneeded = () => {
                const database = request.result;
                for (const name of ["tasks", "notes", "subjects"]) {
                    if (!database.objectStoreNames.contains(name)) {
                        database.createObjectStore(name, { keyPath: "localId" });
                    }
                }
            };
            request.onsuccess = () => {
                const database = request.result;
                database.onversionchange = () => database.close();
                if (settled) {
                    database.close();
                    return;
                }
                settled = true;
                resolve(database);
            };
            request.onerror = () => {
                if (settled) return;
                settled = true;
                reject(request.error || new Error("Browser storage could not be opened."));
            };
            request.onblocked = () => {
                if (settled) return;
                settled = true;
                reject(new Error("Offline storage is locked by another SortaTask tab. Close other SortaTask tabs and reload."));
            };
        });
    }

    async function migrateLegacyTaskIds() {
        const records = await all("tasks");
        for (const record of records) {
            if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(record.localId)) {
                await remove("tasks", record.localId);
                record.localId = id();
                await save("tasks", record);
            }
        }
    }

    function element(tag, text, className) {
        const node = document.createElement(tag);
        if (text !== undefined) node.textContent = text;
        if (className) node.className = className;
        return node;
    }

    function button(label, className, handler) {
        const node = element("button", label, className);
        node.type = "button";
        node.addEventListener("click", handler);
        return node;
    }

    function makeRecord(values) {
        return { localId: id(), serverId: null, dirty: true, deleted: false, ...values };
    }

    async function merge(store, remoteRecords, normalize) {
        const localRecords = await all(store);
        const localByServerId = new Map(localRecords.filter(item => item.serverId).map(item => [item.serverId, item]));
        const remoteIds = new Set(remoteRecords.map(item => item.id));
        for (const remote of remoteRecords) {
            const existing = localByServerId.get(remote.id);
            if (!existing || !existing.dirty) {
                await save(store, normalize(remote, existing));
            }
        }
        for (const existing of localRecords) {
            if (existing.serverId && !remoteIds.has(existing.serverId) && !existing.dirty) {
                await remove(store, existing.localId);
            }
        }
    }

    const subjectFromServer = (item, existing) => ({
        localId: existing?.localId || id(), serverId: item.id, name: item.name,
        colorTag: item.colorTag || "#2563eb", dirty: false, deleted: false
    });
    const taskFromServer = (item, existing, subjects) => ({
        localId: existing?.localId || id(), serverId: item.id, title: item.title,
        description: item.description || "", dueDate: item.dueDate, priority: item.priority,
        subjectId: item.subjectId, subjectLocalId: subjects.find(subject => subject.serverId === item.subjectId)?.localId || null,
        isComplete: item.isComplete, isInbox: item.isInbox, createdAt: item.createdAt,
        dirty: false, deleted: false
    });
    const noteFromServer = (item, existing, subjects) => ({
        localId: existing?.localId || id(), serverId: item.id, title: item.title,
        contents: item.contents, subjectId: item.subjectId,
        subjectLocalId: subjects.find(subject => subject.serverId === item.subjectId)?.localId || null,
        createdAt: item.createdAt, updatedAt: item.updatedAt, dirty: false, deleted: false
    });

    async function refreshFromServer() {
        const [taskResponse, snapshotResponse] = await Promise.all([
            fetchWithTimeout("/api/tasks", { credentials: "same-origin" }),
            fetchWithTimeout("/api/offline/snapshot", { credentials: "same-origin" })
        ]);
        if (!taskResponse.ok) throw new Error("Task download failed (" + taskResponse.status + ").");
        if (!snapshotResponse.ok) throw new Error("Notes and subjects download failed (" + snapshotResponse.status + ").");
        const tasks = await taskResponse.json();
        const snapshot = await snapshotResponse.json();
        await merge("subjects", snapshot.subjects, subjectFromServer);
        const subjects = await all("subjects");
        await merge("tasks", tasks, (item, existing) => taskFromServer(item, existing, subjects));
        await merge("notes", snapshot.notes, (item, existing) => noteFromServer(item, existing, subjects));
    }

    async function getToken() {
        const existing = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
        if (existing) return existing;
        const response = await fetchWithTimeout("/api/tasks/token", { credentials: "same-origin" });
        if (!response.ok) throw new Error("Could not prepare secure sync (" + response.status + ").");
        return (await response.json()).token;
    }

    async function postChanges(url, records, serialize, store) {
        for (let start = 0; start < records.length; start += 100) {
            const batch = records.slice(start, start + 100);
            const token = await getToken();
            const response = await fetchWithTimeout(url, {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": token },
                body: JSON.stringify(batch.map(serialize))
            });
            if (!response.ok) throw new Error("Sync failed (" + response.status + "): " + await response.text());
            const result = await response.json();
            for (const acknowledgement of result.results) {
                const record = batch.find(item => item.localId === acknowledgement.localId);
                if (!record) continue;
                if (acknowledgement.conflict) {
                    record.serverId = null;
                    record.dirty = true;
                    record.conflict = null;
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
        if (!userId || syncing) return;
        if (!navigator.onLine) {
            const pending = (await Promise.all([all("tasks"), all("notes"), all("subjects")]))
                .flat().filter(item => item.dirty).length;
            setStatus("Offline — " + pending + " unsynced change(s) saved on this device.");
            return;
        }
        syncing = true;
        try {
            await refreshFromServer();
            const subjects = (await all("subjects")).filter(item => item.dirty && !item.deleted);
            if (subjects.length) {
                await postChanges("/api/offline/subjects/sync", subjects, item => ({
                    localId: item.localId, serverId: item.serverId, name: item.name, colorTag: item.colorTag
                }), "subjects");
            }

            const subjectList = await all("subjects");
            const subjectIdFor = localId => subjectList.find(item => item.localId === localId)?.serverId || null;
            let tasks = (await all("tasks")).filter(item => item.dirty);
            if (tasks.length) {
                await postChanges("/api/tasks/sync", tasks, item => ({
                    localId: item.localId, serverId: item.serverId, deleted: item.deleted,
                    title: item.title, description: item.description, dueDate: item.dueDate,
                    priority: item.priority, subjectId: subjectIdFor(item.subjectLocalId) || item.subjectId,
                    isComplete: item.isComplete
                }), "tasks");
            }

            const notes = (await all("notes")).filter(item => item.dirty);
            if (notes.length) {
                await postChanges("/api/offline/notes/sync", notes, item => ({
                    localId: item.localId, serverId: item.serverId, deleted: item.deleted,
                    title: item.title, contents: item.contents,
                    subjectId: subjectIdFor(item.subjectLocalId) || item.subjectId
                }), "notes");
            }
            await refreshFromServer();
            const pending = (await Promise.all([all("tasks"), all("notes"), all("subjects")]))
                .flat().filter(item => item.dirty).length;
            setStatus(pending ? "Online — " + pending + " item(s) are waiting to sync." : "Online — everything is synced.");
            if (page) await renderWorkspace();
        } catch (error) {
            setStatus(error.message + " Local changes are still saved on this device.");
        } finally {
            syncing = false;
        }
    }

    function subjectOptions(subjects, selected) {
        const select = element("select");
        const inbox = element("option", "Inbox / no subject");
        inbox.value = "";
        select.append(inbox);
        for (const subject of subjects.filter(item => !item.deleted)) {
            const option = element("option", subject.name);
            option.value = subject.localId;
            option.selected = subject.localId === selected;
            select.append(option);
        }
        return select;
    }

    async function storeUpdate(store, record, values) {
        Object.assign(record, values, { dirty: true, conflict: null });
        await save(store, record);
        await renderWorkspace();
        await sync();
    }

    function renderSubject(subject) {
        const card = element("article", undefined, "workspace-card");
        const form = element("form");
        const name = element("input");
        name.required = true;
        name.maxLength = 100;
        name.value = subject.name;
        const color = element("input");
        color.type = "color";
        color.value = /^#[0-9a-f]{6}$/i.test(subject.colorTag || "") ? subject.colorTag : "#2563eb";
        const submit = element("button", "Save subject");
        form.append(element("label", "Subject name"), name, element("label", "Color"), color, submit);
        form.addEventListener("submit", async event => {
            event.preventDefault();
            await storeUpdate("subjects", subject, { name: name.value.trim(), colorTag: color.value });
        });
        card.append(form);
        if (subject.dirty) card.append(element("p", "Waiting to sync", "muted"));
        return card;
    }

    function renderTask(task, subjects) {
        if (task.deleted) return null;
        const card = element("article", undefined, "workspace-card");
        const form = element("form");
        const title = element("input");
        title.required = true;
        title.maxLength = 200;
        title.value = task.title;
        const description = element("textarea");
        description.maxLength = 4000;
        description.value = task.description || "";
        const dueDate = element("input");
        dueDate.type = "datetime-local";
        if (task.dueDate) {
            const date = new Date(task.dueDate);
            date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
            dueDate.value = date.toISOString().slice(0, 16);
        }
        const priority = element("select");
        for (const value of ["Low", "Medium", "High"]) {
            const option = element("option", value);
            option.value = value;
            option.selected = task.priority === value;
            priority.append(option);
        }
        const subject = subjectOptions(subjects, task.subjectLocalId);
        const saveButton = element("button", "Save task");
        form.append(element("label", "Title"), title, element("label", "Details"), description,
            element("label", "Due date"), dueDate, element("label", "Priority"), priority,
            element("label", "Subject"), subject, saveButton);
        form.addEventListener("submit", async event => {
            event.preventDefault();
            await storeUpdate("tasks", task, {
                title: title.value.trim(), description: description.value,
                dueDate: dueDate.value ? new Date(dueDate.value).toISOString() : null,
                priority: priority.value, subjectLocalId: subject.value || null,
                subjectId: null, isInbox: !subject.value
            });
        });
        const actions = element("div", undefined, "workspace-actions");
        actions.append(button(task.isComplete ? "Mark incomplete" : "Mark complete", "secondary", () => storeUpdate("tasks", task, { isComplete: !task.isComplete })));
        actions.append(button("Delete task", "danger", async () => {
            if (!confirm("Delete this task?")) return;
            if (task.serverId) await storeUpdate("tasks", task, { deleted: true });
            else { await remove("tasks", task.localId); await renderWorkspace(); }
        }));
        card.append(element("h3", task.title), form, actions);
        if (task.dirty) card.append(element("p", "Waiting to sync", "muted"));
        return card;
    }

    function renderNote(note, subjects) {
        if (note.deleted) return null;
        const card = element("article", undefined, "workspace-card");
        const form = element("form");
        const title = element("input");
        title.required = true;
        title.maxLength = 200;
        title.value = note.title;
        const contents = element("textarea");
        contents.required = true;
        contents.maxLength = 200000;
        contents.rows = 7;
        contents.value = note.contents;
        const subject = subjectOptions(subjects, note.subjectLocalId);
        const submit = element("button", "Save note");
        form.append(element("label", "Title"), title, element("label", "Contents"), contents,
            element("label", "Subject"), subject, submit);
        form.addEventListener("submit", async event => {
            event.preventDefault();
            await storeUpdate("notes", note, { title: title.value.trim(), contents: contents.value, subjectLocalId: subject.value || null, subjectId: null });
        });
        const actions = element("div", undefined, "workspace-actions");
        actions.append(button("Delete note", "danger", async () => {
            if (!confirm("Delete this note?")) return;
            if (note.serverId) await storeUpdate("notes", note, { deleted: true });
            else { await remove("notes", note.localId); await renderWorkspace(); }
        }));
        card.append(element("h3", note.title), form, actions);
        if (note.dirty) card.append(element("p", "Waiting to sync", "muted"));
        return card;
    }

    async function renderInbox(tasks, notes, subjects) {
        const inbox = document.getElementById("inbox-list");
        inbox.replaceChildren();
        const entries = [
            ...tasks.filter(item => !item.deleted && !item.subjectLocalId && !item.subjectId).map(item => ({ type: "tasks", record: item, title: "Task: " + item.title })),
            ...notes.filter(item => !item.deleted && !item.subjectLocalId && !item.subjectId).map(item => ({ type: "notes", record: item, title: "Note: " + item.title }))
        ];
        if (!entries.length) inbox.append(element("p", "Your inbox is clear."));
        for (const entry of entries) {
            const row = element("div", undefined, "workspace-card inbox-row");
            row.append(element("strong", entry.title));
            const select = subjectOptions(subjects, null);
            const assign = button("Assign", "secondary", async () => {
                if (!select.value) return;
                await storeUpdate(entry.type, entry.record, { subjectLocalId: select.value, subjectId: null, isInbox: false });
            });
            row.append(select, assign);
            inbox.append(row);
        }
    }

    async function renderWorkspace() {
        if (!page) return;
        const [tasks, notes, subjects] = await Promise.all([all("tasks"), all("notes"), all("subjects")]);
        const taskList = document.getElementById("task-list");
        const noteList = document.getElementById("note-list");
        const subjectList = document.getElementById("subject-list");
        taskList.replaceChildren();
        noteList.replaceChildren();
        subjectList.replaceChildren();

        const activeTasks = tasks.filter(item => !item.deleted);
        const activeNotes = notes.filter(item => !item.deleted);
        const activeSubjects = subjects.filter(item => !item.deleted);
        document.getElementById("task-count").textContent = String(activeTasks.length);
        document.getElementById("note-count").textContent = String(activeNotes.length);
        document.getElementById("subject-count").textContent = String(activeSubjects.length);
        document.getElementById("pending-count").textContent = String([...tasks, ...notes, ...subjects].filter(item => item.dirty).length);
        for (const select of document.querySelectorAll("select[data-subject-options]")) {
            const selected = select.value;
            select.replaceChildren();
            const blank = element("option", "Inbox / no subject");
            blank.value = "";
            select.append(blank);
            for (const subject of activeSubjects) {
                const option = element("option", subject.name);
                option.value = subject.localId;
                select.append(option);
            }
            select.value = selected;
        }

        if (!activeTasks.length) taskList.append(element("p", "No tasks saved yet."));
        for (const item of activeTasks) taskList.append(renderTask(item, activeSubjects));
        if (!activeNotes.length) noteList.append(element("p", "No notes saved yet."));
        for (const item of activeNotes) noteList.append(renderNote(item, activeSubjects));
        if (!activeSubjects.length) subjectList.append(element("p", "No subjects saved yet."));
        for (const item of activeSubjects) subjectList.append(renderSubject(item));
        await renderInbox(tasks, notes, activeSubjects);
    }

    function showView(name) {
        for (const view of document.querySelectorAll("[data-view]")) view.hidden = view.dataset.view !== name;
        for (const tab of document.querySelectorAll("[data-tab]")) {
            const selected = tab.dataset.tab === name;
            tab.setAttribute("aria-current", selected ? "page" : "false");
        }
        localStorage.setItem("sortatask-offline-view", name);
    }

    window.addEventListener("sortatask:logout", () => db?.close());

    async function initialize() {
        if (!userId) {
            setStatus("No offline account is saved on this browser. Sign in online and open SortaTask once first.");
            if (page) {
                page.querySelector("nav").hidden = true;
                page.querySelector("main").hidden = true;
            }
            return;
        }
        setStatus("Opening saved offline data…");
        localStorage.setItem(userKey, userId);
        db = await openDatabase();
        await migrateLegacyTaskIds();
        setStatus(navigator.onLine ? "Saved offline data is ready. Checking for updates…" : "Offline data is ready on this device.");
        if (page) {
            page.querySelector("nav").hidden = false;
            page.querySelector("main").hidden = false;
        }
        if (page) {
            document.getElementById("return-online").hidden = false;
            document.getElementById("return-online").addEventListener("click", () => location.assign("/StudyTask/Index"));
            document.querySelectorAll("[data-tab]").forEach(tab => tab.addEventListener("click", () => showView(tab.dataset.tab)));
            document.querySelectorAll("[data-create]").forEach(link => link.addEventListener("click", () => showView(link.dataset.create)));

            document.getElementById("new-task-form").addEventListener("submit", async event => {
                event.preventDefault();
                const form = event.currentTarget;
                const data = new FormData(form);
                await save("tasks", makeRecord({
                    title: String(data.get("title")).trim(), description: String(data.get("description") || ""),
                    dueDate: data.get("dueDate") ? new Date(data.get("dueDate")).toISOString() : null,
                    priority: String(data.get("priority") || "Medium"), subjectLocalId: String(data.get("subjectLocalId") || "") || null,
                    subjectId: null, isComplete: false, isInbox: !data.get("subjectLocalId"), createdAt: new Date().toISOString()
                }));
                form.reset();
                await renderWorkspace();
                await sync();
                showView("tasks");
            });
            document.getElementById("new-note-form").addEventListener("submit", async event => {
                event.preventDefault();
                const form = event.currentTarget;
                const data = new FormData(form);
                await save("notes", makeRecord({
                    title: String(data.get("title")).trim(), contents: String(data.get("contents")),
                    subjectLocalId: String(data.get("subjectLocalId") || "") || null, subjectId: null,
                    createdAt: new Date().toISOString(), updatedAt: new Date().toISOString()
                }));
                form.reset();
                await renderWorkspace();
                await sync();
                showView("notes");
            });
            document.getElementById("new-subject-form").addEventListener("submit", async event => {
                event.preventDefault();
                const form = event.currentTarget;
                const data = new FormData(form);
                await save("subjects", makeRecord({ name: String(data.get("name")).trim(), colorTag: String(data.get("colorTag")), }));
                form.reset();
                await renderWorkspace();
                await sync();
                showView("subjects");
            });
            document.getElementById("quick-add-form").addEventListener("submit", async event => {
                event.preventDefault();
                const form = event.currentTarget;
                const data = new FormData(form);
                const title = String(data.get("title")).trim();
                const type = String(data.get("type"));
                const subjectLocalId = String(data.get("subjectLocalId") || "") || null;
                if (type === "note") {
                    await save("notes", makeRecord({ title, contents: title, subjectLocalId, subjectId: null, createdAt: new Date().toISOString(), updatedAt: new Date().toISOString() }));
                } else {
                    await save("tasks", makeRecord({ title, description: "", dueDate: null, priority: "Medium", subjectLocalId, subjectId: null, isComplete: false, isInbox: !subjectLocalId, createdAt: new Date().toISOString() }));
                }
                form.reset();
                await renderWorkspace();
                await sync();
            });
            await renderWorkspace();
            showView(localStorage.getItem("sortatask-offline-view") || "dashboard");
        }
        await sync();
        window.addEventListener("online", sync);
    }

    if (!window.indexedDB) {
        setStatus("Offline storage is not available in this browser.");
        return;
    }
    initialize().catch(error => setStatus("Offline workspace could not be opened: " + error.message));
})();
