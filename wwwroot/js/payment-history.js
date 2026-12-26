/* Opens an invoice from the history as a small scene.
   Paid: printed, torn off, stamped on the desk. Refunded: then shredded into the bin. Not completed: the printer stops halfway. */
(() => {
    "use strict";
    const W = 360, H = 560, PW = 198, BASE = 214, PH = 286, K = 1.2, SW = PW * K, SH = PH * K, MID = W / 2;
    const SLOT = 404;                       // printer paper slot
    const HEAD = 322, BLADE = 374, FLOOR = 530; // shredder slot, underside of its head, bottom of its bin
    const COLUMNS = 16, ROWS = 7, FEED_SCALE = .86;
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)");
    const tr = text => window.speakUpLocale?.translate(text) ?? text;
    const clamp = value => Math.min(1, Math.max(0, value));
    const span = (ms, from, length) => clamp((ms - from) / length);
    const smooth = value => value * value * (3 - 2 * value);
    const mix = (a, b, amount) => a + (b - a) * amount;
    const noise = n => { const value = Math.sin(n * 127.1 + 11.7) * 43758.5453; return value - Math.floor(value); };
    const states = {
        paid: { stamp: "PAID", badge: "PAID", color: "#0b7a55", note: "Payment completed" },
        refunded: { stamp: "REFUNDED", badge: "REFUNDED", color: "#b3261e", note: "Refunded in full" },
        open: { stamp: "NOT COMPLETED", badge: "UNPAID", color: "#8a6100", note: "This payment was not completed" }
    };
    // Scene timing in milliseconds.
    const PRINT = 2100, TEAR = PRINT + 200, LAND = TEAR + 380, PRESS = LAND + 620, HIT = PRESS + 330, LIFT = HIT + 170, DONE = LIFT + 520;
    const RISE = DONE + 150, FEED = RISE + 750, FEEDING = 2700, SETTLE = 1000;
    const JAM = 1500, totals = { paid: DONE, refunded: FEED + FEEDING + SETTLE, open: JAM + 1500 };

    function canvasOf(width, height) { const canvas = document.createElement("canvas"); canvas.width = Math.round(width); canvas.height = Math.round(height); return canvas; }

    // What the machines sound like, at the moments they do it.
    const printing = (from, to, count) => Array.from({ length: count }, (_, i) => ({ at: from + (to - from) * i / count, type: "line" }));
    function cuesFor(state) {
        if (state === "open") return [...printing(100, JAM, 24), ...[0, 300, 600].map(late => ({ at: JAM + late, type: "strain" })), { at: JAM + 1000, type: "beep" }, { at: JAM + 1220, type: "beep" }];
        const cues = [...printing(100, PRINT, 24), { at: TEAR, type: "tear" }, { at: LAND, type: "lay" }, { at: HIT, type: "stamp" }];
        return state === "paid" ? cues : [...cues, { at: RISE, type: "slide" }, { at: FEED - 200, type: "shred", length: FEEDING + 350 }, { at: FEED + FEEDING + 150, type: "settle" }];
    }

    // The checkout receipt with a longer tail, which leaves clear space for the stamp.
    function buildPaper(details, scale) {
        const base = window.SpeakUpPayment.paper(details, scale), paper = canvasOf(PW * scale, PH * scale), c = paper.getContext("2d");
        c.scale(scale, scale);
        c.drawImage(base, 0, base.height - 4, base.width, 2, 0, BASE - 2, PW, PH - BASE + 2);
        c.drawImage(base, 0, 0, PW, BASE);
        const font = getComputedStyle(document.body).fontFamily;
        c.textAlign = "center"; c.fillStyle = "#76637f"; c.font = `600 8.5px ${font}`; c.fillText(details.date, PW / 2, 208);
        c.strokeStyle = "#cbb9d2"; c.setLineDash([3, 3]); c.beginPath(); c.moveTo(16, 219); c.lineTo(PW - 16, 219); c.stroke();
        for (let i = 0; i < 420; i++) { c.fillStyle = i % 2 ? "#ffffff66" : "#6b4a5a14"; c.fillRect(noise(i) * PW, noise(i + 900) * PH, 1 + noise(i + 50) * 2, .7); }
        // Serrated edges left by the printer's cutter.
        c.globalCompositeOperation = "destination-out"; c.fillStyle = "#000";
        for (const [edge, inward] of [[0, 3], [PH, -3]]) {
            c.beginPath(); c.moveTo(0, edge);
            for (let x = 0; x < PW; x += 5.5) { c.lineTo(x + 2.75, edge + inward); c.lineTo(x + 5.5, edge); }
            c.fill();
        }
        return paper;
    }

    // Rubber stamps never print evenly: the ink has gaps and a lighter side.
    function buildStamped(paper, scale, state) {
        const { stamp, color } = states[state], ink = canvasOf(PW * scale, 90 * scale), i = ink.getContext("2d");
        const font = document.documentElement.dir === "rtl" ? getComputedStyle(document.body).fontFamily : "Archivo,system-ui,sans-serif";
        i.scale(scale, scale); i.translate(PW / 2, 45); i.rotate(-.09);
        i.font = `900 22px ${font}`; i.textAlign = "center"; i.textBaseline = "middle";
        const width = Math.min(148, i.measureText(tr(stamp)).width) + 26;
        i.strokeStyle = i.fillStyle = color;
        i.lineWidth = 3.2; i.beginPath(); i.roundRect(-width / 2, -20, width, 40, 6); i.stroke();
        i.lineWidth = 1; i.beginPath(); i.roundRect(-width / 2 + 4.5, -15.5, width - 9, 31, 3); i.stroke();
        i.fillText(tr(stamp), 0, 1.5, 148);
        i.globalCompositeOperation = "destination-out";
        for (let n = 0; n < 420; n++) { i.globalAlpha = .25 + noise(n + 7) * .6; i.beginPath(); i.arc((noise(n) - .5) * width, (noise(n + 300) - .5) * 44, .3 + noise(n + 600) * .9, 0, 7); i.fill(); }
        i.globalAlpha = 1; const fade = i.createLinearGradient(-width / 2, 0, width / 2, 0);
        fade.addColorStop(0, "#0000"); fade.addColorStop(.65, "#0000"); fade.addColorStop(1, "#0006"); i.fillStyle = fade; i.fillRect(-width, -40, width * 2, 80);
        const stamped = canvasOf(paper.width, paper.height), c = stamped.getContext("2d");
        c.drawImage(paper, 0, 0); c.globalCompositeOperation = "multiply"; c.drawImage(ink, 0, 207 * scale);
        return stamped;
    }

    function scene(canvas, details, state, from = 0, onEnd = () => {}) {
        const ratio = Math.min(3, Math.max(2, window.devicePixelRatio || 1)), scale = ratio * K;
        canvas.width = W * ratio; canvas.height = H * ratio;
        const c = canvas.getContext("2d");
        const plain = buildPaper(details, scale), stamped = state === "open" ? plain : buildStamped(plain, scale, state);
        const box = (x, y, width, height, radius, fill) => { c.fillStyle = fill; c.beginPath(); c.roundRect(x, y, width, height, radius); c.fill(); };
        const shade = (y1, y2, ...stops) => { const g = c.createLinearGradient(0, y1, 0, y2); stops.forEach(([at, color]) => g.addColorStop(at, color)); return g; };
        const light = (x, y, color) => { c.save(); c.shadowColor = color; c.shadowBlur = 12; box(x - 3.5, y - 3.5, 7, 7, 4, color); c.restore(); box(x - 2, y - 2.4, 2.4, 1.8, 1, "#fff9"); };

        function room(desk) {
            c.fillStyle = shade(0, H, [0, "#3a1b59"], [.8, "#2a0f43"], [1, "#1d0a30"]); c.fillRect(0, 0, W, H);
            const lamp = c.createRadialGradient(MID, 60, 10, MID, 160, 330);
            lamp.addColorStop(0, "#ffe9c238"); lamp.addColorStop(1, "#ffe9c200"); c.fillStyle = lamp; c.fillRect(0, 0, W, H);
            c.fillStyle = shade(500, H, [0, "#6b4330"], [.12, "#543322"], [1, "#2e1a12"]); c.fillRect(0, 500, W, 60);
            c.fillStyle = "#ffffff1f"; c.fillRect(0, 500, W, 1);
            if (desk <= 0) return;
            // Looking down at the desk: wood grain and a writing pad.
            c.save(); c.globalAlpha = desk;
            c.fillStyle = shade(0, H, [0, "#7a4d37"], [1, "#4d2e20"]); c.fillRect(0, 0, W, H);
            for (let i = 0; i < 46; i++) {
                const y = noise(i + 20) * H, wave = (noise(i + 70) - .5) * 26;
                c.strokeStyle = noise(i) > .5 ? "#2e1a1224" : "#e0a98018"; c.lineWidth = .6 + noise(i + 5) * 1.8;
                c.beginPath(); c.moveTo(0, y); c.bezierCurveTo(W * .3, y + wave, W * .65, y - wave, W, y + wave * .4); c.stroke();
            }
            c.shadowColor = "#0008"; c.shadowBlur = 16; c.shadowOffsetY = 6; box(20, 24, W - 40, H - 48, 16, "#33174f"); c.shadowColor = "transparent";
            c.strokeStyle = "#b995d64d"; c.lineWidth = 1.2; c.setLineDash([6, 4]); c.beginPath(); c.roundRect(29, 33, W - 58, H - 66, 10); c.stroke(); c.setLineDash([]);
            const glow = c.createRadialGradient(130, 120, 10, MID, 250, 340); glow.addColorStop(0, "#ffe9c230"); glow.addColorStop(1, "#00000040"); c.fillStyle = glow; c.fillRect(0, 0, W, H);
            c.restore();
        }

        // Draws the paper in thin rows from its bottom edge upward, so it can bend.
        function sheet(image, { x = MID, bottom, fed = SH, size = 1, bend = 0, rotate = 0, lift = 6, time = 0, fade = 0 }) {
            if (fed <= 1) return;
            const width = SW * size, visible = fed * size, step = 2;
            c.save(); c.translate(x, bottom); c.rotate(rotate);
            const offset = up => bend * (Math.sin(up / SH * 3.2 + time / 380) * 3 * up / SH + 7 * (up / SH) ** 2);
            if (visible > 14) {
                c.save(); c.shadowColor = "#0a031499"; c.shadowBlur = (6 + lift * 1.6) * ratio; c.shadowOffsetY = lift * ratio; c.shadowOffsetX = lift * .5 * ratio;
                c.fillStyle = "#f6eee0"; c.beginPath(); c.moveTo(-width / 2 + 4, -5); c.lineTo(width / 2 - 4, -5); c.lineTo(width / 2 - 4 + offset(visible), -visible + 6); c.lineTo(-width / 2 + 4 + offset(visible), -visible + 6); c.fill(); c.restore();
            }
            for (let row = 0; row < visible; row += step) {
                const up = visible - row, tall = Math.min(step, up), left = -width / 2 + offset(up);
                c.drawImage(image, 0, row / size / SH * image.height, image.width, tall / size / SH * image.height, left, -up, width, tall + .5);
                if (bend) {
                    const dark = bend * (.05 + .05 * Math.sin(up / SH * 7 + time / 340)) + (up < 18 ? (18 - up) / 18 * .3 * bend : 0);
                    c.fillStyle = `rgba(60,30,70,${dark.toFixed(3)})`; c.fillRect(left, -up, width, tall);
                }
                if (fade && up < fade) { c.fillStyle = `rgba(252,245,233,${(.92 * (1 - up / fade)).toFixed(3)})`; c.fillRect(left, -up, width, tall); }
            }
            c.restore();
        }

        function printer(y, text, lamp, front) {
            c.save(); c.translate(0, y);
            if (!front) { // back wall of the paper opening
                box(MID - 146, SLOT - 12, 292, 40, 16, shade(SLOT - 12, SLOT + 20, [0, "#8c7a9c"], [1, "#4c3a5e"]));
                box(MID - SW / 2 - 8, SLOT - 5, SW + 16, 12, 5, "#0d0616"); c.restore(); return;
            }
            c.save(); c.shadowColor = "#0009"; c.shadowBlur = 22 * ratio; c.shadowOffsetY = 10 * ratio;
            box(MID - 152, SLOT + 1, 304, 126, 20, shade(SLOT, SLOT + 127, [0, "#f4eff8"], [.1, "#d9cfe3"], [.62, "#b4a5c4"], [1, "#7c6b90"])); c.restore();
            // Serrated cutter along the opening.
            c.fillStyle = "#6d6178"; c.beginPath(); c.moveTo(MID - SW / 2 - 6, SLOT + 5);
            for (let x = MID - SW / 2 - 6; x < MID + SW / 2 + 5; x += 5) { c.lineTo(x + 2.5, SLOT - 1); c.lineTo(x + 5, SLOT + 5); } c.fill();
            box(MID - 140, SLOT + 9, 280, 1.4, 1, "#ffffffb0"); box(MID - 140, SLOT + 34, 280, 1.2, 1, "#5d4b7055");
            box(MID - 128, SLOT + 48, 154, 34, 7, "#1a0c28"); box(MID - 125, SLOT + 51, 148, 28, 5, shade(SLOT + 51, SLOT + 79, [0, "#9fd8b4"], [1, "#7fbf98"]));
            c.fillStyle = "#12351f"; c.textAlign = "center"; c.textBaseline = "middle"; c.font = `700 12px ${document.documentElement.dir === "rtl" ? getComputedStyle(document.body).fontFamily : "ui-monospace,Consolas,monospace"}`;
            c.fillText(text, MID - 51, SLOT + 65.5, 138);
            light(MID + 52, SLOT + 65, lamp);
            box(MID + 76, SLOT + 52, 46, 26, 13, shade(SLOT + 52, SLOT + 78, [0, "#6b3f96"], [1, "#43206a"])); box(MID + 80, SLOT + 54, 38, 6, 4, "#ffffff2e");
            c.fillStyle = "#57208c"; c.font = "800 11px Archivo,system-ui,sans-serif"; c.fillText("SpeakUp", MID, SLOT + 104);
            box(MID - 126, SLOT + 125, 34, 7, 3, "#2c1b3b"); box(MID + 92, SLOT + 125, 34, 7, 3, "#2c1b3b");
            c.restore();
        }

        function rubberStamp(x, y, height) {
            // The shadow closes in as the stamp gets near the paper.
            c.save(); c.globalAlpha = .5 - height * .32; c.filter = `blur(${(2 + height * 12) * ratio / 2}px)`; box(x - 78 + height * 26, y - 20 + height * 34, 156, 44, 8, "#12051f"); c.restore();
            c.save(); c.translate(x + height * 70, y - height * 330); c.rotate(-.09 + height * .3);
            box(-84, 10, 168, 13, 3, "#2a1a22");
            box(-88, -16, 176, 28, 6, shade(-16, 12, [0, "#d9995c"], [.25, "#b8743c"], [1, "#7a4320"])); box(-84, -14, 168, 3, 2, "#ffe3bd66");
            box(-22, -34, 44, 20, 4, shade(-34, -14, [0, "#e8dcc2"], [.5, "#b39a68"], [1, "#6f5a35"]));
            const knob = c.createLinearGradient(-26, 0, 26, 0); knob.addColorStop(0, "#5a2d14"); knob.addColorStop(.3, "#c98348"); knob.addColorStop(.5, "#a8632f"); knob.addColorStop(1, "#4a230f");
            c.fillStyle = knob; c.beginPath(); c.moveTo(-15, -32); c.bezierCurveTo(-10, -62, -28, -74, -26, -96); c.bezierCurveTo(-24, -122, 24, -122, 26, -96); c.bezierCurveTo(28, -74, 10, -62, 15, -32); c.fill();
            c.fillStyle = "#ffe9cf55"; c.beginPath(); c.ellipse(-9, -98, 5, 11, .3, 0, 7); c.fill();
            c.restore();
        }

        // Every scrap keeps its own piece of the invoice, bottom of the paper first.
        const pieceW = SW * FEED_SCALE / COLUMNS, pieceH = SH * FEED_SCALE / ROWS, scraps = [];
        for (let row = 0; row < ROWS; row++) for (let column = 0; column < COLUMNS; column++) {
            const id = row * COLUMNS + column, late = noise(id + 40) * .35;
            scraps.push({ row, column, id, late, angle: (noise(id) - .5) * 3, curl: (noise(id + 9) - .5) * 9, back: noise(id + 77) > .68,
                x: MID + (column - (COLUMNS - 1) / 2) * pieceW * .93 + (noise(id + 200) - .5) * 26,
                y: FLOOR - 9 - row * 9.5 - noise(id + 300) * 13 + Math.abs(column - (COLUMNS - 1) / 2) * row * .55 });
        }
        // Slows down for a moment, as if the motor takes the load.
        const motor = value => value - Math.sin(value * Math.PI * 4) * .022;

        function bin(ms) {
            c.save(); c.beginPath(); c.roundRect(62, BLADE + 8, W - 124, FLOOR - BLADE - 6, 10); c.clip();
            const eaten = motor(span(ms, FEED, FEEDING)) * ROWS;
            for (const scrap of scraps) {
                const out = eaten - scrap.row;
                if (out <= 0) continue;
                const startX = MID + (scrap.column - (COLUMNS - 1) / 2) * pieceW;
                let x = startX, y = BLADE + (Math.min(out, 1) - .5) * pieceH, angle = 0;
                if (out > 1 || eaten >= ROWS) {
                    // A cut scrap keeps falling after the paper has gone through.
                    const freed = FEED + FEEDING * (scrap.row + 1) / ROWS + scrap.late * 260, fall = clamp((ms - freed) / (430 + scrap.late * 700));
                    x = mix(startX, scrap.x, fall) + Math.sin(fall * 9 + scrap.id) * 5 * (1 - fall); y = mix(BLADE + pieceH / 2, scrap.y, fall * fall); angle = scrap.angle * smooth(fall);
                }
                c.save(); c.translate(x, y); c.rotate(angle);
                const slices = 5, tall = pieceH / slices, sourceW = stamped.width / COLUMNS, sourceH = stamped.height / ROWS;
                for (let s = 0; s < slices; s++) {
                    const bow = Math.sin((s + .5) / slices * Math.PI) * scrap.curl * clamp(out - 1), left = -pieceW / 2 + .6 + bow, top = -pieceH / 2 + s * tall;
                    if (scrap.back) { c.fillStyle = "#eee3d3"; c.fillRect(left, top, pieceW - 1.2, tall + .4); }
                    else c.drawImage(stamped, scrap.column * sourceW, stamped.height - (scrap.row + 1) * sourceH + s * sourceH / slices, sourceW, sourceH / slices, left, top, pieceW - 1.2, tall + .4);
                    c.fillStyle = `rgba(45,20,60,${(.03 + s * .035 + noise(scrap.id + 5) * .12).toFixed(3)})`; c.fillRect(left, top, pieceW - 1.2, tall + .4);
                }
                c.restore();
            }
            c.restore();
        }

        function shredder(y, ms) {
            const running = ms >= FEED - 200 && ms < FEED + FEEDING + 150;
            c.save(); c.translate(running ? Math.sin(ms / 13) * .7 : 0, y + (running ? Math.sin(ms / 17) * .5 : 0));
            c.save(); c.shadowColor = "#000a"; c.shadowBlur = 24 * ratio; c.shadowOffsetY = 6 * ratio;
            box(44, BLADE - 6, W - 88, FLOOR - BLADE + 20, 16, shade(BLADE, FLOOR, [0, "#4a3560"], [1, "#22112f"])); c.restore();
            box(60, BLADE + 6, W - 120, FLOOR - BLADE - 2, 12, "#12071c"); box(62, BLADE + 8, W - 124, FLOOR - BLADE - 6, 10, shade(BLADE, FLOOR, [0, "#1c0d2a"], [1, "#3a2450"]));
            bin(ms);
            // Clear plastic front.
            c.save(); c.beginPath(); c.roundRect(62, BLADE + 8, W - 124, FLOOR - BLADE - 6, 10); c.clip();
            c.fillStyle = "#ffffff0d"; c.fillRect(0, BLADE, W, 200); c.fillStyle = "#ffffff17"; c.beginPath(); c.moveTo(80, BLADE); c.lineTo(122, BLADE); c.lineTo(66, FLOOR + 10); c.lineTo(24, FLOOR + 10); c.fill();
            c.beginPath(); c.moveTo(134, BLADE); c.lineTo(144, BLADE); c.lineTo(88, FLOOR + 10); c.lineTo(78, FLOOR + 10); c.fill(); c.restore();
            c.save(); c.shadowColor = "#0009"; c.shadowBlur = 10 * ratio; c.shadowOffsetY = 5 * ratio;
            box(30, HEAD + 4, W - 60, BLADE - HEAD, 14, shade(HEAD, BLADE + 4, [0, "#8d7aa3"], [.12, "#5c4774"], [.7, "#3b2851"], [1, "#24142f"])); c.restore();
            box(40, HEAD + 7, W - 80, 1.4, 1, "#ffffff66");
            light(W - 54, HEAD + 32, running ? "#ff5a4a" : "#5fe0ae");
            c.fillStyle = "#e9ddf3"; c.font = "800 12px Archivo,system-ui,sans-serif"; c.textAlign = "center"; c.textBaseline = "middle"; c.fillText("SpeakUp", MID, HEAD + 33);
            c.restore();
            if (running && ms > FEED) for (let i = 0; i < 9; i++) { // paper dust at the slot
                const life = (ms / 520 + noise(i)) % 1, side = noise(i + Math.floor(ms / 520 + noise(i)) * 13) - .5;
                c.fillStyle = `rgba(255,248,235,${(.75 * (1 - life)).toFixed(2)})`; c.fillRect(MID + side * SW * .9 + side * life * 30, HEAD - Math.sin(life * Math.PI) * 20 + life * 6, 1.8, 1.8);
            }
        }

        // The head pulls one text line at a time.
        const lines = value => { const n = value * 24, line = Math.floor(n); return clamp((line + smooth(clamp((n - line) / .6))) / 24); };

        function unfinished(ms) {
            const stopped = ms >= JAM, fed = .6 * SH * lines(span(ms, 100, JAM - 100));
            // Three failed pulls before the printer gives up.
            const tug = stopped && ms < JAM + 900 ? Math.abs(Math.sin((ms - JAM) / 300 * Math.PI)) * 4 * (1 - (ms - JAM) / 900) : 0;
            const jitter = tug ? Math.sin(ms / 12) * .8 : 0, blink = ms >= JAM + 1300 || Math.floor((ms - JAM) / 220) % 2 === 0;
            room(0); c.save(); c.translate(jitter, 0); printer(0, "", "", false);
            sheet(plain, { bottom: SLOT + 3, fed: fed + tug, bend: 1, time: Math.min(ms, JAM + 900), fade: stopped ? 74 : 74 * span(ms, JAM - 600, 600) });
            printer(0, tr(stopped ? "NOT COMPLETED" : "PRINTING"), stopped ? blink ? "#ffb02e" : "#6b4a12" : "#5fe0ae", true); c.restore();
        }

        function finished(ms) {
            const image = ms >= HIT ? stamped : plain, away = smooth(span(ms, TEAR + 180, 520)), desk = smooth(span(ms, TEAR + 200, 600)) * (1 - smooth(span(ms, RISE, 500)));
            const knock = ms >= HIT ? Math.exp(-(ms - HIT) / 75) * Math.cos((ms - HIT) / 16) : 0;
            c.save(); c.translate(0, knock * 5);
            room(desk);
            if (away < 1) printer(away * 200, "", "", false);
            if (ms < TEAR) sheet(image, { bottom: SLOT + 3, fed: SH * lines(span(ms, 100, PRINT - 100)), bend: 1, time: ms });
            else if (ms < RISE) {
                // Pulled sideways across the cutter, then laid down on the pad.
                const rip = smooth(span(ms, TEAR, 300)), land = smooth(span(ms, TEAR + 260, LAND - TEAR + 200));
                sheet(image, { x: MID + rip * 10 * (1 - land), bottom: mix(SLOT + 3 - rip * 14, 448, land), rotate: mix(rip * .085, -.035, land), size: 1 + Math.sin(land * Math.PI) * .07,
                    bend: (1 - land) * .9, lift: mix(6 + rip * 12, 3, land), time: ms });
            } else {
                const ready = smooth(span(ms, RISE + 100, 620)), eaten = motor(span(ms, FEED, FEEDING)), fed = SH * (1 - eaten);
                const bottom = mix(448, HEAD + 6, ready), shake = eaten > 0 && eaten < 1 ? Math.sin(ms / 14) * .9 : 0;
                if (eaten < 1) {
                    // The part below the slot is already inside the machine.
                    c.save(); c.beginPath(); c.rect(0, -20, W, (ready < 1 ? H : HEAD + 6) + 20); c.clip();
                    sheet(image, { x: MID + shake, bottom: bottom + SH * FEED_SCALE * eaten, size: mix(1, FEED_SCALE, ready), rotate: mix(-.035, 0, ready), bend: ready * .35 * (1 - eaten), lift: mix(3, 8, ready), time: ms });
                    c.restore();
                }
                shredder((1 - smooth(span(ms, RISE, 600))) * 270, ms);
            }
            if (away < 1) printer(away * 200, tr(ms < PRINT ? "PRINTING" : states[state].stamp), ms < PRINT && Math.floor(ms / 90) % 2 ? "#2c6b50" : "#5fe0ae", true);
            if (ms > PRESS && ms < DONE) {
                const height = ms < HIT ? 1 - span(ms, PRESS, HIT - PRESS) ** 2.4 : smooth(span(ms, LIFT, DONE - LIFT));
                rubberStamp(MID - 1, 448 - (PH - 252) * K, height * 1.35);
            }
            c.restore();
        }

        const total = totals[state];
        const sound = window.SpeakUpInvoiceSound, cues = cuesFor(state);
        let frame = 0, now = total;
        const draw = ms => { c.setTransform(ratio, 0, 0, ratio, 0, 0); c.clearRect(0, 0, W, H); (state === "open" ? unfinished : finished)(ms); };
        const finish = () => { cancelAnimationFrame(frame); sound?.stop(); now = total; draw(total); onEnd(); };
        const listen = () => { if (now < total) sound?.start(cues, () => now); };
        return {
            finish, listen,
            play() {
                cancelAnimationFrame(frame);
                if (reduced.matches) { finish(); return; }
                const started = performance.now();
                const step = time => { now = Math.min(total, from + Math.max(0, time - started)); draw(now); if (now < total) frame = requestAnimationFrame(step); else onEnd(); };
                now = from; draw(from); frame = requestAnimationFrame(step); listen();
            },
            stop() { cancelAnimationFrame(frame); sound?.stop(); }
        };
    }

    function open(entry) {
        const { item, amount, reference, state, date } = entry.dataset, info = states[state];
        // Right after a refund the paid invoice is already on the desk, so the scene starts there.
        const live = "invoiceLive" in entry.dataset;
        const overlay = document.createElement("dialog");
        overlay.className = "invoice-view"; overlay.dataset.state = state;
        overlay.innerHTML = '<canvas aria-hidden="true"></canvas><button type="button" class="invoice-view__sound"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 9.5v5h3.5L12 18.5v-13L7.5 9.5z"/><path class="is-on" d="M15 9a4 4 0 0 1 0 6M17.5 6.5a8 8 0 0 1 0 11"/><path class="is-off" d="m15.5 9.5 5 5m0-5-5 5"/></svg></button><p class="invoice-view__note" role="status"></p>' +
            '<div class="invoice-view__actions"><button type="button" data-replay></button><a></a><button type="button" data-close></button></div>';
        const note = text => overlay.querySelector("p").textContent = `${tr(text)} · ${tr(amount)} · \u2066${tr(date)}\u2069`;
        note(live ? "Refunding your payment" : info.note);
        overlay.setAttribute("aria-label", `${tr(item)} #${reference}`);
        overlay.querySelector("[data-replay]").textContent = tr("Replay");
        overlay.querySelector("[data-close]").textContent = tr("Close");
        const link = overlay.querySelector("a"), canvas = overlay.querySelector("canvas");
        // The example invoice has no saved payment to open.
        link.hidden = "example" in entry.dataset;
        link.href = entry.getAttribute("href");
        link.textContent = tr(live ? "Payment history" : state === "open" ? "Continue payment" : "View details");
        document.body.append(overlay); overlay.showModal();
        const player = scene(canvas, { item, amount, reference, date: tr(date), badge: live ? "PAID" : info.badge, noCard: true }, state, live ? LAND + 120 : 0, () => live && note("Your money is back"));
        const speaker = overlay.querySelector(".invoice-view__sound"), sound = window.SpeakUpInvoiceSound;
        const label = () => { speaker.setAttribute("aria-pressed", String(sound.enabled)); speaker.title = tr("Sound"); speaker.setAttribute("aria-label", tr("Sound")); };
        if (!sound || reduced.matches) speaker.remove();
        else { label(); speaker.addEventListener("click", () => { sound.enabled = !sound.enabled; label(); if (sound.enabled) player.listen(); }); }
        player.play();
        canvas.addEventListener("click", () => player.finish());
        overlay.querySelector("[data-replay]").addEventListener("click", () => player.play());
        overlay.querySelector("[data-close]").addEventListener("click", () => overlay.close());
        overlay.addEventListener("click", event => { if (event.target === overlay) overlay.close(); });
        overlay.addEventListener("close", () => { player.stop(); overlay.remove(); entry.focus(); });
    }

    document.querySelectorAll("[data-invoice]").forEach(entry => entry.addEventListener("click", event => {
        // Without the drawing helpers the link still opens the payment page.
        if (!window.SpeakUpPayment?.paper || typeof HTMLDialogElement !== "function" || event.ctrlKey || event.metaKey) return;
        event.preventDefault();
        open(entry);
    }));

    // Set by the server once, on the first page after a refund.
    const refunded = document.querySelector("[data-invoice-live]");
    const ready = document.readyState === "loading" ? new Promise(done => document.addEventListener("DOMContentLoaded", done, { once: true })) : Promise.resolve();
    if (refunded && window.SpeakUpPayment?.paper && typeof HTMLDialogElement === "function")
        ready.then(() => Promise.race([document.fonts.ready, new Promise(done => setTimeout(done, 1200))])).then(() => open(refunded));
})();
