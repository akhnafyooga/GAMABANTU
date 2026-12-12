// Small pointer effects and a confetti burst. Plain JS, no library.
// Everything is skipped when the person asks for reduced motion.
(() => {
    const reduce = window.matchMedia("(prefers-reduced-motion: reduce)");
    const finePointer = window.matchMedia("(pointer: fine)");
    const root = document.documentElement;

    // ---- Cursor glow behind the page (see .g-sheet::after in ui.css) ----------
    let glowFrame = 0;
    window.addEventListener("pointermove", (e) => {
        if (reduce.matches || !finePointer.matches || glowFrame) return;
        glowFrame = requestAnimationFrame(() => {
            root.style.setProperty("--gb-mx", `${e.clientX}px`);
            root.style.setProperty("--gb-my", `${e.clientY}px`);
            root.classList.add("gb-pointer");
            glowFrame = 0;
        });
    }, { passive: true });
    document.addEventListener("pointerleave", () => root.classList.remove("gb-pointer"));

    // ---- 3D tilt with a glare that follows the cursor ([data-tilt]) ----------
    const maxTilt = 5; // degrees
    let tilted = null;

    const reset = (el) => {
        el.style.removeProperty("--tilt-x");
        el.style.removeProperty("--tilt-y");
        el.classList.remove("is-tilting");
    };

    document.addEventListener("pointermove", (e) => {
        if (reduce.matches || !finePointer.matches) return;
        const el = e.target instanceof Element ? e.target.closest("[data-tilt]") : null;
        if (tilted && tilted !== el) reset(tilted);
        tilted = el;
        if (!el) return;
        const r = el.getBoundingClientRect();
        const px = (e.clientX - r.left) / r.width;
        const py = (e.clientY - r.top) / r.height;
        el.style.setProperty("--tilt-x", `${((px - 0.5) * 2 * maxTilt).toFixed(2)}deg`);
        el.style.setProperty("--tilt-y", `${((0.5 - py) * 2 * maxTilt).toFixed(2)}deg`);
        el.style.setProperty("--glare-x", `${(px * 100).toFixed(1)}%`);
        el.style.setProperty("--glare-y", `${(py * 100).toFixed(1)}%`);
        el.classList.add("is-tilting");
    }, { passive: true });

    document.addEventListener("pointerout", (e) => {
        if (tilted && !(e.relatedTarget instanceof Node && tilted.contains(e.relatedTarget))) {
            reset(tilted);
            tilted = null;
        }
    });

    // ---- Confetti burst, called from Blazor after a claim or a confirmation ----
    // Colours come from the design tokens in app.css.
    const tokens = ["--gb-lime", "--gb-green-300", "--gb-green-700", "--gb-green-500", "--gb-surface", "--gb-sand"];

    window.gbConfetti = (x, y) => {
        if (reduce.matches) return;
        const canvas = document.createElement("canvas");
        canvas.className = "gb-confetti";
        canvas.setAttribute("aria-hidden", "true");
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        canvas.width = innerWidth * dpr;
        canvas.height = innerHeight * dpr;
        document.body.appendChild(canvas);
        const style = getComputedStyle(root);
        const colours = tokens.map((t) => style.getPropertyValue(t).trim() || "#deff74");
        const ctx = canvas.getContext("2d");
        ctx.scale(dpr, dpr);

        const ox = x ?? innerWidth / 2;
        const oy = y ?? innerHeight * 0.4;
        const pieces = Array.from({ length: 90 }, () => {
            const angle = Math.random() * Math.PI * 2;
            const speed = 4 + Math.random() * 8;
            return {
                x: ox, y: oy,
                vx: Math.cos(angle) * speed,
                vy: Math.sin(angle) * speed - 6,
                w: 5 + Math.random() * 6, h: 8 + Math.random() * 8,
                spin: Math.random() * Math.PI, vs: (Math.random() - 0.5) * 0.4,
                c: colours[(Math.random() * colours.length) | 0],
            };
        });

        const start = performance.now();
        const life = 1600;
        const step = (now) => {
            const t = now - start;
            ctx.clearRect(0, 0, innerWidth, innerHeight);
            ctx.globalAlpha = Math.max(0, 1 - t / life);
            for (const p of pieces) {
                p.vy += 0.32;
                p.vx *= 0.985;
                p.x += p.vx;
                p.y += p.vy;
                p.spin += p.vs;
                ctx.save();
                ctx.translate(p.x, p.y);
                ctx.rotate(p.spin);
                ctx.fillStyle = p.c;
                ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h * Math.abs(Math.cos(p.spin * 2)) + 1);
                ctx.restore();
            }
            if (t < life) requestAnimationFrame(step);
            else canvas.remove();
        };
        requestAnimationFrame(step);
    };
})();

// The website asks for news only while someone is looking at it.
window.gbVisible = () => document.visibilityState === "visible";
