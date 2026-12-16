if ("serviceWorker" in navigator) {
    window.addEventListener("load", () => {
        navigator.serviceWorker.register("/service-worker.js")
            .catch(error => console.error("SortaTask offline support could not be installed.", error));
    });
}

const logoutForm = document.querySelector('form[action*="Account/Logout"], form[action*="Account%2FLogout"]');
if (logoutForm) {
    logoutForm.addEventListener("submit", event => {
        const activeUserId = localStorage.getItem("sortatask-offline-user")
            || document.getElementById("offline-user")?.dataset.userId;
        if (!activeUserId || !window.indexedDB) {
            localStorage.removeItem("sortatask-offline-user");
            navigator.serviceWorker?.controller?.postMessage({ type: "CLEAR_USER_PAGES" });
            return;
        }

        if (!confirm("Log out and remove this account's offline tasks from this device? Make sure queued changes have synced first.")) {
            event.preventDefault();
            return;
        }

        event.preventDefault();
        window.dispatchEvent(new Event("sortatask:logout"));
        let submitted = false;
        const continueLogout = () => {
            if (submitted) return;
            submitted = true;
            navigator.serviceWorker?.controller?.postMessage({ type: "CLEAR_USER_PAGES", userId: activeUserId });
            localStorage.removeItem("sortatask-offline-prefetch-v3-" + activeUserId);
            localStorage.removeItem("sortatask-offline-user");
            logoutForm.submit();
        };
        const timeout = window.setTimeout(continueLogout, 1000);
        const request = indexedDB.deleteDatabase("sortatask-offline-" + activeUserId);
        request.onsuccess = () => {
            window.clearTimeout(timeout);
            continueLogout();
        };
        request.onerror = () => {
            console.error("SortaTask could not remove this account's offline data.", request.error);
            window.clearTimeout(timeout);
            continueLogout();
        };
        request.onblocked = () => {
            console.warn("SortaTask offline data could not be removed because another tab is using it.");
            window.clearTimeout(timeout);
            continueLogout();
        };
    });
}
