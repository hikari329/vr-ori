mergeInto(LibraryManager.library, {
    $MobileBrowser: {
        sample: null,
        active: false,
        permission: null,
        preventContextMenu: function (event) {
            event.preventDefault();
        },
        readOrientation: function (event) {
            if ([event.alpha, event.beta, event.gamma].every(Number.isFinite)) {
                MobileBrowser.sample = [event.alpha, event.beta, event.gamma];
            }
        },
        requestOrientation: function () {
            // Safari requires this call inside a trusted gesture on the page.
            if (navigator.userActivation && !navigator.userActivation.isActive) return;
            window.removeEventListener("touchend", MobileBrowser.requestOrientation, true);
            window.removeEventListener("click", MobileBrowser.requestOrientation, true);
            window.DeviceOrientationEvent.requestPermission().then(function (status) {
                MobileBrowser.permission = status;
                if (status === "granted" && MobileBrowser.active) {
                    window.addEventListener("deviceorientation", MobileBrowser.readOrientation);
                }
            }).catch(function () {
                // The Unity view continues to accept touch input.
            });
        }
    },

    MobileBrowser_UsesTouch: function () {
        return window.matchMedia("(pointer: coarse)").matches ||
            (navigator.maxTouchPoints > 0 && !window.matchMedia("(pointer: fine)").matches) ? 1 : 0;
    },

    MobileBrowser_Start__deps: ["$MobileBrowser"],
    MobileBrowser_Start: function () {
        Module.canvas.addEventListener("contextmenu", MobileBrowser.preventContextMenu);
        if (!(navigator.maxTouchPoints > 0) && !window.matchMedia("(pointer: coarse)").matches) return;
        MobileBrowser.active = true;

        var container = document.getElementById("unity-container");
        if (container && container.contains(Module.canvas)) {
            var viewport = document.querySelector('meta[name="viewport"]');
            if (!viewport) {
                viewport = document.createElement("meta");
                viewport.name = "viewport";
                document.head.appendChild(viewport);
            }
            viewport.content = "width=device-width, initial-scale=1, viewport-fit=cover";

            Object.assign(container.style, {
                position: "fixed", inset: "0", transform: "none",
                width: "100%", height: "100%", boxSizing: "border-box",
                padding: "env(safe-area-inset-top) env(safe-area-inset-right) env(safe-area-inset-bottom) env(safe-area-inset-left)",
                background: "#000"
            });
            if (CSS.supports("height", "100dvh")) container.style.height = "100dvh";
            Object.assign(Module.canvas.style, {
                display: "block", width: "100%", height: "100%", touchAction: "none"
            });
            var footer = document.getElementById("unity-footer");
            if (footer) footer.style.display = "none";
        }

        if (!window.isSecureContext || !window.DeviceOrientationEvent) return;
        if (MobileBrowser.permission === "granted" ||
            typeof window.DeviceOrientationEvent.requestPermission !== "function") {
            window.addEventListener("deviceorientation", MobileBrowser.readOrientation);
        } else if (MobileBrowser.permission !== "denied") {
            window.addEventListener("touchend", MobileBrowser.requestOrientation, true);
            window.addEventListener("click", MobileBrowser.requestOrientation, true);
        }
    },

    MobileBrowser_Read__deps: ["$MobileBrowser"],
    MobileBrowser_Read: function (destination) {
        if (!MobileBrowser.sample) return 0;
        var angle = window.screen.orientation ? window.screen.orientation.angle : window.orientation;
        HEAPF32.set(MobileBrowser.sample, destination >> 2);
        HEAPF32[(destination >> 2) + 3] = angle || 0;
        return 1;
    },

    MobileBrowser_Stop__deps: ["$MobileBrowser"],
    MobileBrowser_Stop: function () {
        Module.canvas.removeEventListener("contextmenu", MobileBrowser.preventContextMenu);
        MobileBrowser.active = false;
        window.removeEventListener("deviceorientation", MobileBrowser.readOrientation);
        window.removeEventListener("touchend", MobileBrowser.requestOrientation, true);
        window.removeEventListener("click", MobileBrowser.requestOrientation, true);
        MobileBrowser.sample = null;
    }
});
