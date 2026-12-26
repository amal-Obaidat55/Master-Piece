/* Plays the payment acceptance scene. "Paid" appears only after `request` reports success. */
(() => {
    "use strict";
    const W = 400, SLOT = 233, REST = { x: 0, y: 0, r: -3.5, s: 0.824 }, HIDDEN_Y = 196, KNOB = 246;
    const PAPER = { w: 198, h: 214 };
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)");
    const clamp = value => Math.min(1, Math.max(0, value));
    const smooth = value => { const t = clamp(value); return t * t * (3 - 2 * t); };
    const rtl = () => document.documentElement.dir === "rtl";
    const tr = text => window.speakUpLocale?.translate(text) ?? text;
    const at = ({ x, y, r, s }) => `translate(${x}px,${y}px) rotate(${r}deg) scale(${s})`;

    const markup = `
      <div class="pt-backdrop"></div>
      <div class="pt-fit">
        <div class="pt-panel"></div>
        <div class="pt-scene">
          <div class="pt-glow"></div>
          <div class="pt-ring" aria-hidden="true"><svg viewBox="0 0 140 140">
            <circle class="pt-wave" cx="70" cy="70" r="44"/><circle class="pt-wave" cx="70" cy="70" r="55"/><circle class="pt-wave" cx="70" cy="70" r="66"/>
            <circle class="pt-disc" cx="70" cy="70" r="33"/><circle class="pt-arc" cx="70" cy="70" r="33" pathLength="100"/>
            <g class="pt-dots"><circle cx="60" cy="70" r="2.7"/><circle cx="70" cy="70" r="2.7"/><circle cx="80" cy="70" r="2.7"/></g>
            <path class="pt-check" pathLength="100" d="M58 71l8.5 8.5L83 62"/></svg></div>
          <div class="pt-rear"></div>
          <div class="pt-slot"><div class="pt-card"></div></div>
          <canvas class="pt-receipt" aria-hidden="true"></canvas>
          <div class="pt-front"><span class="pt-led"></span><div class="pt-track">
            <div class="pt-fill"></div><div class="pt-paid"></div><div class="pt-edge"></div>
            <span class="pt-label pt-label--start"></span><span class="pt-label pt-label--busy">Processing…</span><span class="pt-label pt-label--paid"></span>
            <span class="pt-knob"><svg class="pt-arrow" viewBox="0 0 24 24"><path d="M5 12h14M13 6l6 6-6 6"/></svg><svg class="pt-tick" viewBox="0 0 24 24"><path d="m5 12 4.5 4.5L19 7"/></svg></span>
          </div></div>
        </div>
        <button type="button" class="pt-sound"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 9.5v5h3.5L12 18.5v-13L7.5 9.5z"/><path class="is-on" d="M15 9a4 4 0 0 1 0 6M17.5 6.5a8 8 0 0 1 0 11"/><path class="is-off" d="m15.5 9.5 5 5m0-5-5 5"/></svg></button>
        <button type="button" class="pt-skip">Continue</button>
      </div>
      <span class="pt-status" role="status"></span>`;

    function drawPaper(details, ratio) {
        const paper = document.createElement("canvas");
        paper.width = PAPER.w * ratio; paper.height = PAPER.h * ratio;
        const c = paper.getContext("2d"); c.scale(ratio, ratio);
        const base = c.createLinearGradient(0, 0, PAPER.w, 0);
        base.addColorStop(0, "#f1e9dc"); base.addColorStop(.14, "#fffaf0"); base.addColorStop(.7, "#fdf6e9"); base.addColorStop(1, "#e6dbcd");
        c.fillStyle = base; c.fillRect(0, 0, PAPER.w, PAPER.h);
        const ar = rtl(); c.direction = ar ? "rtl" : "ltr";
        // Arabic receipts mirror their columns.
        const text = (value, x, y, font, color = "#2b0e43", align = "left", max) => { if (ar && align !== "center") { x = PAPER.w - x; align = align === "left" ? "right" : "left"; } c.font = font; c.fillStyle = color; c.textAlign = align; c.fillText(value, x, y, max); };
        const rule = y => { c.strokeStyle = "#cbb9d2"; c.setLineDash([3, 3]); c.beginPath(); c.moveTo(16, y); c.lineTo(PAPER.w - 16, y); c.stroke(); c.setLineDash([]); };
        const body = getComputedStyle(document.body).fontFamily, sans = rtl() ? body : '"Instrument Sans",system-ui,sans-serif', head = rtl() ? body : "Archivo,system-ui,sans-serif", mid = PAPER.w / 2, right = PAPER.w - 16;
        text("SpeakUp", mid, 42, "800 21px Archivo,system-ui,sans-serif", "#2b0e43", "center");
        text(tr("RECEIPT"), mid, 57, `600 8.5px ${sans}`, "#76637f", "center");
        rule(68);
        text(tr(details.item), 16, 87, `600 11.5px ${sans}`, "#4c3759", "left", 100);
        text(tr(details.amount), right, 87, `600 11.5px ${sans}`, "#4c3759", "right");
        rule(98);
        text(tr("Total"), 16, 120, `800 13px ${sans}`);
        text(tr(details.amount), right, 121, `800 17px ${head}`, "#2b0e43", "right");
        if (!details.noCard) text(ar ? "\u200e•••• 4242" : "•••• 4242", 16, 141, `700 10.5px ${sans}`, "#4c3759");
        c.font = `800 9px ${sans}`; const badge = Math.max(42, c.measureText(tr(details.badge)).width + 14);
        c.fillStyle = "#edc1ef"; c.beginPath(); c.roundRect(ar ? 16 : right - badge, 130, badge, 16, 5); c.fill();
        text(tr(details.badge), ar ? 16 + badge / 2 : right - badge / 2, 141.5, `800 9px ${sans}`, "#57208c", "center");
        // Decorative bars seeded by the order reference; this is not a scannable code.
        let seed = [...details.reference].reduce((sum, char) => sum * 31 + char.charCodeAt(0) >>> 0, 7);
        c.fillStyle = "#2b0e43";
        for (let x = 16; x < right - 3;) { seed = seed * 1103515245 + 12345 >>> 0; const bar = 1 + (seed >>> 16) % 3; c.fillRect(x, 156, bar, 24); x += bar + 1 + (seed >>> 20) % 2; }
        text(details.reference, mid, 194, `600 8.5px ${sans}`, "#76637f", "center");
        return paper;
    }

    // Row-by-row drawing gives the paper a soft bend, sway and rolled top edge.
    function receiptPrinter(canvas, details) {
        const ratio = Math.min(3, Math.max(2, window.devicePixelRatio || 1));
        canvas.width = W * ratio; canvas.height = SLOT * ratio;
        const paper = drawPaper(details, ratio), c = canvas.getContext("2d");
        let running = true, started = performance.now(), printing = false, torn = false;
        // Two feeds with a short stop between them, as a real printer does.
        const feedAt = ms => ms < 1050 ? .6 * (1 - Math.pow(1 - ms / 1050, 1.45)) : ms < 1450 ? .6 : ms < 2050 ? .6 + .4 * smooth((ms - 1450) / 600) : 1;
        function frame(now) {
            if (!running) return;
            requestAnimationFrame(frame);
            if (!printing) return;
            const ms = now - started, fed = feedAt(Math.max(0, ms)) * PAPER.h, moving = ms < 1050 || ms > 1450 && ms < 2050 ? 1 : .35;
            c.setTransform(ratio, 0, 0, ratio, 0, 0); c.clearRect(0, 0, W, SLOT);
            const sway = Math.sin(ms / 235) * 2.2 * moving, lean = (Math.sin(ms / 410) * .9 + .9) * Math.PI / 180;
            c.translate(W / 2, SLOT); c.rotate(lean * .8);
            c.shadowColor = "transparent";
            const step = 1;
            for (let row = 0; row < fed; row += step) {
                const up = fed - row, u = up / PAPER.h, w = PAPER.w * (1 + .075 * u);
                const bend = Math.sin(u * 3.4 + ms / 330) * 2.3 * u + sway * u * u + 5 * u * u, x = -PAPER.w / 2 + bend - 1;
                c.drawImage(paper, 0, row * ratio, paper.width, step * ratio, x, -up, w, step + .6);
                const shade = .055 + .055 * Math.sin(u * 7 + ms / 300) + (up < 16 ? (16 - up) / 16 * .22 : 0);
                c.fillStyle = `rgba(66,34,84,${shade.toFixed(3)})`; c.fillRect(x, -up, w, step + .1);
            }
            if (fed > 3) {
                const u = fed / PAPER.h, w = PAPER.w * (1 + .075 * u) + 5, x = -PAPER.w / 2 + Math.sin(u * 3.4 + ms / 330) * 2.3 * u + sway * u * u + 5 * u * u - 2, h = 5 + 5 * u;
                const roll = c.createLinearGradient(0, -fed - 2, 0, -fed + h);
                roll.addColorStop(0, "#fffdf7"); roll.addColorStop(.6, "#efe5d6"); roll.addColorStop(1, "#bfaeb9");
                c.fillStyle = roll; c.beginPath(); c.moveTo(x, -fed - 2); c.lineTo(x + w, -fed); c.quadraticCurveTo(x + w + 2, -fed + h * .5, x + w - 5, -fed + h * .7); c.lineTo(x + 1, -fed + h); c.closePath(); c.fill();
            }
        }
        requestAnimationFrame(frame);
        return { start() { started = performance.now(); printing = true; }, stop() { running = false; } };
    }

    /**
     * @param {{card: HTMLElement, from?: DOMRect, details: {item,amount,start,paid,badge,reference}, request: () => Promise<boolean>}} options
     * @returns {Promise<{accepted: boolean, close: () => Promise<void>}>}
     */
    async function play({ card, from, details, request }) {
        const overlay = document.createElement("div");
        overlay.className = "pt-overlay"; overlay.tabIndex = -1;
        overlay.setAttribute("role", "dialog"); overlay.setAttribute("aria-modal", "true"); overlay.setAttribute("aria-label", "Payment");
        overlay.innerHTML = markup;
        const $ = selector => overlay.querySelector(selector);
        $(".pt-label--start").textContent = tr(details.start); $(".pt-label--paid").textContent = tr(details.paid);
        overlay.querySelectorAll(".pt-label").forEach(label => { label.dir = document.documentElement.dir || "ltr"; });
        const holder = $(".pt-card"), stage = card.cloneNode(true), scene = $(".pt-scene"), slot = $(".pt-slot"), fit = $(".pt-fit"), skip = $(".pt-skip");
        stage.classList.remove("is-flipped", "is-verifying"); stage.dataset.active = ""; stage.removeAttribute("style"); stage.dir = document.documentElement.dir || "ltr";
        holder.append(stage);
        const resize = () => { fit.style.transform = `scale(${Math.min(1, (innerWidth - 24) / W, (innerHeight - 24) / 500)})`; };
        document.body.append(overlay); document.body.classList.add("pt-open"); resize();
        addEventListener("resize", resize);
        const behind = [...document.body.children].filter(node => node !== overlay && !node.inert);
        behind.forEach(node => { node.inert = true; });
        overlay.focus({ preventScroll: true });
        // Waits run on the animation clock, so a background tab cannot put the steps out of order.
        const pause = ms => overlay.animate({}, { duration: ms }).finished;
        const say = text => { $(".pt-status").textContent = text; };
        const move = (target, frames, duration, easing = "ease", delay = 0) => {
            const node = typeof target === "string" ? $(target) : target;
            return node.animate(frames, { duration, easing, delay, fill: "both" }).finished;
        };
        const fade = (target, to, duration, delay = 0) => move(target, { opacity: [getComputedStyle($(target)).opacity, to] }, duration, "ease", delay);

        // Each step of the scene sounds as it happens, because the middle waits for the server.
        const sound = window.SpeakUpInvoiceSound, speaker = $(".pt-sound");
        let over = false, held = false;
        const hear = (...cues) => { if (!over) sound?.add(cues.map(([type, at = 0, length]) => ({ type, at, length }))); };
        const label = () => { speaker.setAttribute("aria-pressed", String(sound.allowed && !held)); speaker.title = tr("Sound"); speaker.setAttribute("aria-label", tr("Sound")); };
        if (sound) {
            label();
            speaker.addEventListener("click", () => { if (!held) sound.enabled = !sound.allowed; held = false; label(); });
            // Any other click lets the sound through as well, so the button follows.
            overlay.addEventListener("click", event => { if (held && !speaker.contains(event.target)) { held = false; label(); } });
            setTimeout(() => { held = sound.blocked; label(); }, 400);
        } else speaker.remove();

        const printer = receiptPrinter($(".pt-receipt"), details);
        document.fonts?.load("800 21px Archivo").catch(() => {});
        async function close() {
            over = true;
            removeEventListener("resize", resize);
            await overlay.animate({ opacity: [1, 0] }, { duration: 320, easing: "ease", fill: "both" }).finished;
            printer.stop(); overlay.remove(); document.body.classList.remove("pt-open");
            behind.forEach(node => { node.inert = false; });
        }

        // The card travels from its place on the page to the terminal.
        let begin = { x: 0, y: -46, r: -9, s: .7 };
        if (from?.width) {
            const box = fit.getBoundingClientRect(), k = box.width / W;
            begin = { x: (from.left + from.width / 2 - box.left) / k - 200, y: (from.top + from.height / 2 - box.top) / k - 129, r: 0, s: from.width / k / 330 };
        }
        fade(".pt-backdrop", 1, 420);
        move(".pt-panel", { opacity: [0, 1], transform: ["translateY(18px) scale(.97)", "none"] }, 520, "cubic-bezier(.2,.8,.25,1)");
        for (const part of [".pt-rear", ".pt-front"]) move(part, { opacity: [0, 1], transform: ["translateY(34px)", "none"] }, 560, "cubic-bezier(.2,.8,.25,1)", 60);
        if (!from?.width) holder.animate({ opacity: [0, 1] }, { duration: 260 });
        hear(["swish", 120]);
        await move(holder, { transform: [at(begin), at(REST)] }, 760, "cubic-bezier(.3,.75,.2,1)");
        scene.classList.add("is-clipped"); slot.classList.add("is-clipped");
        await pause(260);

        // Card and knob share one eased progress, so they stay locked together.
        const outcome = request().catch(() => false);
        const slide = { duration: 1200, easing: "cubic-bezier(.42,.08,.5,.95)" };
        const entering = [{ transform: at(REST) }, { transform: at({ x: 0, y: HIDDEN_Y * .42, r: 0, s: REST.s }), offset: .42 }, { transform: at({ x: 0, y: HIDDEN_Y, r: .8, s: REST.s }) }];
        const timed = (node, frames, backwards) => node.animate(frames, { ...slide, duration: backwards ? 800 : slide.duration, direction: backwards ? "reverse" : "normal", fill: "both" }).finished;
        const knobFrames = [{ transform: "translateX(0)" }, { transform: `translateX(${KNOB}px)` }], fillFrames = [{ transform: "translateX(-246px)" }, { transform: "translateX(0)" }];
        stage.classList.add("is-verifying");
        say("Processing payment");
        fade(".pt-label--start", 0, 330, 160); fade(".pt-glow", 1, 700, 520); fade(".pt-label--busy", 1, 240, 980);
        hear(["card", 0, slide.duration], ["reading", slide.duration + 260]);
        await Promise.all([timed(holder, entering), timed($(".pt-knob"), knobFrames), timed($(".pt-fill"), fillFrames)]);

        move(".pt-ring", { opacity: [0, 1], transform: ["scale(.82)", "scale(1)"] }, 300, "cubic-bezier(.2,.8,.3,1)");
        await move(".pt-arc", { strokeDashoffset: [100, 42] }, 560, "ease-in-out");
        const accepted = await outcome;

        const reinsert = async () => {
            stage.classList.remove("is-verifying");
            hear(["eject", 0, 800]);
            await Promise.all([timed(holder, entering, true), timed($(".pt-knob"), knobFrames, true), timed($(".pt-fill"), fillFrames, true), fade(".pt-label--start", 1, 260, 500)]);
        };
        if (!accepted) {
            say("The payment was not confirmed");
            hear(["declined"]);
            fade(".pt-ring", 0, 220); fade(".pt-label--busy", 0, 200); fade(".pt-glow", 0, 400);
            await reinsert(); await pause(200);
            return { accepted, close };
        }

        let finish; const skipped = new Promise(done => { finish = done; });
        skip.addEventListener("click", finish, { once: true });
        overlay.addEventListener("keydown", event => { if (event.key === "Escape") finish(); });
        async function celebrate() {
            hear(["approved", 90]);
            fade(".pt-dots", 0, 120);
            move(".pt-check", { strokeDashoffset: [100, 0] }, 260, "ease-out", 110);
            move(".pt-arc", { strokeDashoffset: [42, 0] }, 380, "ease-out");
            await pause(260);
            fade(".pt-label--busy", 0, 130); fade(".pt-paid", 1, 230); fade(".pt-label--paid", 1, 200, 90);
            fade(".pt-arrow", 0, 170); move(".pt-tick", { opacity: [0, 1], transform: ["scale(.6)", "scale(1)"] }, 240, "cubic-bezier(.2,.9,.3,1.4)", 60);
            overlay.classList.add("is-paid"); say(tr(details.paid));
            skip.classList.add("is-shown"); skip.focus({ preventScroll: true });
            await pause(530);
            fade(".pt-ring", 0, 270);
            await pause(190);
            printer.start();
            hear(["feed", 0, 1050], ["feed", 1450, 600]); // the two pulls of feedAt
            await pause(2430);
            // Tear off, then sweep up and out to the right.
            const receipt = $(".pt-receipt");
            receipt.style.transformOrigin = "50% 60%";
            hear(["tear"], ["flutter", 170]);
            fade(".pt-label--paid", 0, 180); fade(".pt-paid", 0, 260); fade(".pt-tick", 0, 160); fade(".pt-arrow", 1, 200, 60);
            fade(".pt-glow", 0, 600);
            await move(receipt, [
                { transform: "none", filter: "blur(0)" },
                { transform: "translate(12px,-14px) rotate(1.5deg)", filter: "blur(0)", offset: .22 },
                { transform: "translate(58px,-62px) rotate(8deg)", filter: "blur(.8px)", offset: .5 },
                { transform: "translate(230px,-262px) rotate(24deg)", filter: "blur(1.6px)" }], 620, "cubic-bezier(.5,.05,.8,.6)");
            await reinsert();
            await pause(350);
        }
        await Promise.race([celebrate(), skipped.then(() => { over = true; sound?.stop(); })]);
        return { accepted, close };
    }
    window.SpeakUpPayment = { play, paper: drawPaper, get available() { return !reduced.matches && typeof Element.prototype.animate === "function" && "inert" in HTMLElement.prototype; } };
})();
