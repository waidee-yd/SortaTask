const CACHE_NAME = "sortatask-shell-v9";
const ACTIVE_CACHE = "sortatask-pages-active";
const ACTIVE_KEY = new Request(new URL("/__sortatask_active_user__", self.location.origin));
const APP_SHELL = [
    "/css/site.css",
    "/css/dashboard.css",
    "/css/study-task.css",
    "/css/study-task-index.css",
    "/css/study-task-form.css",
    "/css/inbox.css",
    "/css/study-notes.css",
    "/css/subject.css",
    "/css/subject-workspace.css",
    "/js/site.js",
    "/js/workspace-offline.js",
    "/js/study-task.js",
    "/js/study-task-delete.js",
    "/js/study-notes.js",
    "/js/subject.js",
    "/manifest.webmanifest"
];

self.addEventListener("install", event => {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then(cache => cache.addAll(APP_SHELL))
            .then(() => self.skipWaiting())
    );
});

self.addEventListener("activate", event => {
    event.waitUntil(
        caches.keys()
            .then(keys => Promise.all(keys
                .filter(key => key.startsWith("sortatask-shell-") && key !== CACHE_NAME)
                .map(key => caches.delete(key))))
            .then(() => self.clients.claim())
    );
});

async function clearPrivatePages() {
    const keys = await caches.keys();
    await Promise.all(keys.filter(key => key.startsWith("sortatask-pages-user-")).map(key => caches.delete(key)));
    const active = await caches.open(ACTIVE_CACHE);
    await active.delete(ACTIVE_KEY);
}

self.addEventListener("message", event => {
    if (event.data?.type !== "CLEAR_USER_PAGES") return;
    event.waitUntil(clearPrivatePages());
});

async function activePageCache() {
    const active = await caches.open(ACTIVE_CACHE);
    const response = await active.match(ACTIVE_KEY);
    const userId = response ? await response.text() : null;
    return userId ? "sortatask-pages-user-" + userId : null;
}

async function cacheAuthenticatedPage(request, response) {
    const userId = response.headers.get("X-Sortatask-User");
    if (!userId || !response.ok || !response.headers.get("Content-Type")?.includes("text/html")) return;

    try {
        const cacheName = "sortatask-pages-user-" + userId;
        const keys = await caches.keys();
        await Promise.all(keys.filter(key => key.startsWith("sortatask-pages-user-") && key !== cacheName).map(key => caches.delete(key)));
        const url = new URL(request.url);
        url.search = "";
        url.hash = "";
        const cache = await caches.open(cacheName);
        await cache.put(url.href, response.clone());
        const active = await caches.open(ACTIVE_CACHE);
        await active.put(ACTIVE_KEY, new Response(userId));
    } catch (error) {
        console.error("SortaTask could not cache this offline page.", error);
    }
}

async function cachedPage(request) {
    const cacheName = await activePageCache();
    if (!cacheName) return null;
    const cache = await caches.open(cacheName);
    const url = new URL(request.url);
    url.search = "";
    url.hash = "";
    const cached = await cache.match(url.href);
    if (cached) return cached;
    const editRoute = url.pathname.match(/^\/(StudyTask|StudyNotes|Subject)\/Edit\/\d+\/?$/i);
    if (editRoute) {
        const createPage = await cache.match(new URL("/" + editRoute[1] + "/Create", self.location.origin).href);
        if (createPage) return createPage;
    }
    return await cache.match(new URL("/Home/Dashboard", self.location.origin).href);
}

self.addEventListener("fetch", event => {
    const request = event.request;
    const url = new URL(request.url);
    if (url.origin !== self.location.origin || request.method !== "GET") return;

    if (request.mode === "navigate") {
        event.respondWith((async () => {
            try {
                const response = await fetch(request);
                if (response.status >= 500) {
                    return await cachedPage(request) || response;
                }
                if (response.ok && !response.headers.get("X-Sortatask-User")) {
                    await clearPrivatePages();
                } else {
                    await cacheAuthenticatedPage(request, response);
                }
                return response;
            } catch {
                return await cachedPage(request) || Response.error();
            }
        })());
        return;
    }

    if (request.destination) {
        event.respondWith((async () => {
            try {
                const response = await fetch(request);
                if (response.ok) {
                    try {
                        const cache = await caches.open(CACHE_NAME);
                        await cache.put(request, response.clone());
                    } catch (error) {
                        console.error("SortaTask could not cache this offline asset.", error);
                    }
                }
                return response;
            } catch {
                const cache = await caches.open(CACHE_NAME);
                const url = new URL(request.url);
                url.search = "";
                return await cache.match(request) || await cache.match(url.href) || Response.error();
            }
        })());
        return;
    }

    event.respondWith((async () => {
        try {
            const response = await fetch(request);
            await cacheAuthenticatedPage(request, response);
            return response;
        } catch {
            const cached = await caches.match(request);
            return cached || Response.error();
        }
    })());
});
