/* Short paper scenes for the moments that matter: a report opened, an application sent, a session booked.
   The server names the scene in [data-paper-scene] only after the action worked. Everything here is decoration:
   the page keeps its own message, a click skips to the end, and reduced motion turns the scenes off. */
(() => {
    "use strict";
    const reduced = matchMedia("(prefers-reduced-motion: reduce)");
    const arabic = () => document.documentElement.lang === "ar";
    const tr = text => window.speakUpLocale?.translate(text) ?? text;
    const clamp = value => Math.min(1, Math.max(0, value));
    const span = (ms, from, length) => clamp((ms - from) / length);
    const smooth = value => value * value * (3 - 2 * value);
    const out = value => 1 - (1 - value) ** 3;
    const mix = (a, b, amount) => a + (b - a) * amount;
    const noise = n => { const value = Math.sin(n * 127.1 + 11.7) * 43758.5453; return value - Math.floor(value); };
    // The site's own colours: --ink, --text-2, --ok, --bad, --btn, --hl, --accent-soft and the purple of the page headers.
    const INK = "#1a0d28", SOFT = "#664d73", GREEN = "#0e9f6e", RED = "#e5393b", PURPLE = "#641c9b", PINK = "#edc1ef", CREAM = "#fff3c2", HEADER = "#2b0e43";
    const LATIN = "Archivo,system-ui,sans-serif";

    /* ---------- drawing kit ---------- */

    function sheetOf(width, height, scale, paint) {
        const canvas = document.createElement("canvas"); canvas.width = Math.round(width * scale); canvas.height = Math.round(height * scale);
        const c = canvas.getContext("2d"); c.scale(scale, scale); paint(c);
        return { canvas, width, height };
    }
    const gradient = (c, x1, y1, x2, y2, stops) => { const g = c.createLinearGradient(x1, y1, x2, y2); stops.forEach(([at, color]) => g.addColorStop(at, color)); return g; };
    function box(c, x, y, width, height, radius, fill, stroke) {
        c.beginPath(); c.roundRect(x, y, width, height, radius);
        if (fill) { c.fillStyle = fill; c.fill(); }
        if (stroke) { c.strokeStyle = stroke; c.stroke(); }
    }
    function shadow(c, blur, y, paint, color = "#0a031480") {
        const zoom = Math.hypot(c.getTransform().a, c.getTransform().b);
        c.save(); c.shadowColor = color; c.shadowBlur = blur * zoom; c.shadowOffsetY = y * zoom; paint(); c.restore();
    }
    // Draws one line of text and shortens it with an ellipsis when it does not fit.
    function write(c, value, x, y, { size = 12, weight = 600, color = INK, align = "center", max = 999, latin = false } = {}) {
        let text = String(value ?? ""); const hasArabic = /[\u0600-\u06ff]/.test(text);
        c.font = `${weight} ${size}px ${hasArabic || !latin ? getComputedStyle(document.body).fontFamily : LATIN}`;
        c.direction = hasArabic ? "rtl" : "ltr"; c.textAlign = align; c.textBaseline = "middle"; c.fillStyle = color;
        if (c.measureText(text).width > max) { while (text.length > 1 && c.measureText(text + "…").width > max) text = text.slice(0, -1).trimEnd(); text += "…"; }
        c.fillText(text, x, y);
        return c.measureText(text).width;
    }
    function paper(c, width, height, seed = 1) {
        c.fillStyle = gradient(c, 0, 0, width, 0, [[0, "#eeeaf8"], [.1, "#ffffff"], [.75, "#fdfcff"], [1, "#e6e0f3"]]); c.fillRect(0, 0, width, height);
        for (let i = 0; i < 160; i++) { c.fillStyle = i % 2 ? "#ffffff70" : "#641c9b0e"; c.fillRect(noise(i * seed) * width, noise(i + 400 * seed) * height, 1 + noise(i) * 2, .7); }
    }
    // A CV as people recognise it, with lines in place of its text.
    function cvPage(c, width, height, name) {
        paper(c, width, height, 3);
        c.fillStyle = "#641c9b"; c.fillRect(0, 0, width, 5);
        c.fillStyle = "#edc1ef"; c.beginPath(); c.arc(29, 34, 14, 0, 7); c.fill();
        c.fillStyle = "#641c9b"; c.beginPath(); c.arc(29, 30, 5, 0, 7); c.fill(); c.beginPath(); c.ellipse(29, 43, 9, 6, 0, Math.PI, 0); c.fill();
        write(c, name || tr("CV"), 52, 29, { size: 10.5, weight: 800, align: "left", max: width - 64 });
        c.fillStyle = "#d6bfe3"; c.fillRect(52, 39, width * .34, 3.5);
        for (let y = 62, block = 0; y < height - 16; block++) {
            c.fillStyle = "#7526dc"; c.fillRect(15, y, 34 + noise(block + 4) * 26, 4.5); y += 11;
            for (let line = 0; line < 3 + block % 2 && y < height - 12; line++, y += 8.5) { c.fillStyle = "#d6daea"; c.fillRect(15, y, (width - 30) * (.62 + noise(block * 7 + line) * .38), 3); }
            y += 8;
        }
    }
    function put(c, sheet, x, y, { angle = 0, scale = 1, lift = 5, alpha = 1 } = {}) {
        c.save(); c.globalAlpha = alpha; c.translate(x, y); c.rotate(angle); c.scale(scale, scale);
        shadow(c, 5 + lift, lift, () => c.drawImage(sheet.canvas, -sheet.width / 2, -sheet.height / 2, sheet.width, sheet.height));
        c.restore();
    }
    // The same surface as the page headers: deep purple with soft pink rings in the end corner.
    function rings(c, width, size) {
        const x = arabic() ? size * .16 : width - size * .16, y = size * .1;
        for (const [r, alpha] of [[1, "0c"], [.83, "13"], [.66, "19"]]) { c.fillStyle = PINK + alpha; c.beginPath(); c.arc(x, y, size * r, 0, 7); c.fill(); }
        c.fillStyle = HEADER; c.beginPath(); c.arc(x, y, size * .5, 0, 7); c.fill(); c.strokeStyle = PINK + "39"; c.lineWidth = 1; c.stroke();
    }
    function deskTop(c, width, height) { c.fillStyle = HEADER; c.fillRect(0, 0, width, height); rings(c, width, width * .62); }
    function imprint(text, color, scale, size = 20, widest = 170) {
        return sheetOf(widest + 30, 70, scale, c => {
            c.translate(widest / 2 + 15, 35);
            const label = tr(text); c.font = `900 ${size}px ${/[\u0600-\u06ff]/.test(label) ? getComputedStyle(document.body).fontFamily : LATIN}`;
            const width = Math.min(widest, c.measureText(label).width + 26), tall = size + 18;
            c.lineWidth = 3; box(c, -width / 2, -tall / 2, width, tall, 6, null, color); c.lineWidth = 1; box(c, -width / 2 + 4.5, -tall / 2 + 4.5, width - 9, tall - 9, 3, null, color);
            write(c, label, 0, 1, { size, weight: 900, color, max: width - 16, latin: true });
            c.globalCompositeOperation = "destination-out";
            for (let i = 0; i < 260; i++) { c.globalAlpha = .25 + noise(i + 7) * .6; c.beginPath(); c.arc((noise(i) - .5) * width, (noise(i + 300) - .5) * tall, .3 + noise(i + 600) * .8, 0, 7); c.fill(); }
        });
    }
    function inkOn(c, mark, x, y, angle = -.09) { c.save(); c.globalCompositeOperation = "multiply"; c.translate(x, y); c.rotate(angle); c.drawImage(mark.canvas, -mark.width / 2, -mark.height / 2, mark.width, mark.height); c.restore(); }
    // height: 0 touches the paper, 1 is out of the picture.
    function stamper(c, x, y, height, size = 1) {
        c.save(); c.globalAlpha = Math.max(0, .45 - height * .3); box(c, x - 60 * size + height * 20, y - 14 * size + height * 30, 120 * size, 32 * size, 8, "#12051f"); c.restore();
        c.save(); c.translate(x + height * 70, y - height * 330); c.rotate(-.09 + height * .3); c.scale(size, size);
        box(c, -64, 8, 128, 11, 3, "#1b062c"); box(c, -68, -14, 136, 24, 6, gradient(c, 0, -14, 0, 10, [[0, "#b98cf5"], [.25, "#7526dc"], [1, "#4a1478"]]));
        box(c, -18, -30, 36, 18, 4, gradient(c, 0, -30, 0, -12, [[0, "#fff9e0"], [.5, "#fff3c2"], [1, "#cfae5a"]]));
        c.fillStyle = gradient(c, -22, 0, 22, 0, [[0, "#4a1478"], [.3, "#b98cf5"], [.5, "#7526dc"], [1, "#3a0f5e"]]);
        c.beginPath(); c.moveTo(-12, -28); c.bezierCurveTo(-8, -52, -24, -62, -22, -82); c.bezierCurveTo(-20, -104, 20, -104, 22, -82); c.bezierCurveTo(24, -62, 8, -52, 12, -28); c.fill();
        c.restore();
    }
    // Down fast, a short hold, then up. Returns null while the stamp is away.
    const pressing = (ms, hit) => ms < hit - 330 || ms > hit + 640 ? null : ms < hit ? 1.3 * (1 - span(ms, hit - 330, 330) ** 2.4) : 1.3 * smooth(span(ms, hit + 150, 490));
    const knock = (ms, hit) => ms < hit ? 0 : Math.exp(-(ms - hit) / 75) * Math.cos((ms - hit) / 16) * 4;
    function pen(c, x, y, color, angle = -.7) {
        c.save(); c.globalAlpha = .3; c.fillStyle = "#12051f"; c.beginPath(); c.ellipse(x + 30, y + 10, 40, 5, .1, 0, 7); c.fill(); c.restore();
        c.save(); c.translate(x, y); c.rotate(angle);
        c.fillStyle = "#fff9e0"; c.beginPath(); c.moveTo(0, 0); c.lineTo(14, -4.5); c.lineTo(14, 4.5); c.fill(); c.fillStyle = INK; c.fillRect(0, -.8, 7, 1.6);
        box(c, 13, -5.5, 74, 11, 5, gradient(c, 0, -5.5, 0, 5.5, [[0, "#ffffff"], [.25, color], [1, "#1d0a30"]])); box(c, 58, -7.5, 24, 3, 1.5, "#edc1ef");
        c.restore();
    }
    function seal(c, x, y, size, split = 0) {
        for (const side of [-1, 1]) {
            c.save(); c.translate(x + side * split * 26, y + split * split * 60); c.rotate(side * split * .9); c.globalAlpha = 1 - split;
            c.beginPath(); c.moveTo(0, -size - 3); c.lineTo(-2, -size * .3); c.lineTo(3, size * .2); c.lineTo(0, size + 3); c.lineTo(side * (size + 5), size + 3); c.lineTo(side * (size + 5), -size - 3); c.clip();
            c.fillStyle = "#4a1478"; c.beginPath(); for (let i = 0; i <= 40; i++) { const a = i / 40 * Math.PI * 2, r = size * (.93 + .09 * Math.sin(i * 1.7)); c.lineTo(Math.cos(a) * r, Math.sin(a) * r); } c.fill();
            const shine = c.createRadialGradient(-size * .3, -size * .4, 1, 0, 0, size); shine.addColorStop(0, "#b98cf5"); shine.addColorStop(.6, "#7526dc"); shine.addColorStop(1, "#4a1478");
            c.fillStyle = shine; c.beginPath(); c.arc(0, 0, size * .72, 0, 7); c.fill(); write(c, "S", 0, 1, { size, weight: 900, color: "#fff3c2", latin: true });
            c.restore();
        }
    }
    // Back of an envelope, centred on x and with its opening at y. flap: 1 closed, -1 open.
    const EW = 250, EH = 150;
    function envelopeBack(c, x, y, flap) {
        shadow(c, 14, 8, () => box(c, x - EW / 2, y, EW, EH, 6, "#e2aee6"));
        box(c, x - EW / 2 + 3, y + 2, EW - 6, EH - 5, 4, "#b57fbd");
        if (flap < 0) envelopeFlap(c, x, y, flap);
    }
    function envelopeFlap(c, x, y, flap) {
        c.save(); c.translate(x, y); c.scale(1, flap); c.fillStyle = flap > 0 ? gradient(c, 0, 0, 0, 90, [[0, "#fbeafb"], [1, "#edc1ef"]]) : "#d9a5de";
        shadow(c, 5, 3, () => { c.beginPath(); c.moveTo(-EW / 2 + 1, 0); c.lineTo(-8, 88); c.quadraticCurveTo(0, 95, 8, 88); c.lineTo(EW / 2 - 1, 0); c.fill(); }, "#2b0e4366"); c.restore();
    }
    function envelopeFront(c, x, y) {
        c.fillStyle = gradient(c, 0, y, 0, y + EH, [[0, "#f0cbf2"], [1, "#f8dff8"]]);
        c.beginPath(); c.moveTo(x - EW / 2, y + 3); c.lineTo(x, y + 88); c.lineTo(x + EW / 2, y + 3); c.lineTo(x + EW / 2, y + EH - 5); c.quadraticCurveTo(x + EW / 2, y + EH, x + EW / 2 - 6, y + EH); c.lineTo(x - EW / 2 + 6, y + EH); c.quadraticCurveTo(x - EW / 2, y + EH, x - EW / 2, y + EH - 5); c.fill();
        c.strokeStyle = "#8c4a9659"; c.lineWidth = 1; c.beginPath(); c.moveTo(x - EW / 2 + 3, y + EH - 3); c.lineTo(x - 12, y + 78); c.moveTo(x + EW / 2 - 3, y + EH - 3); c.lineTo(x + 12, y + 78); c.stroke();
    }

    /* ---------- scenes: (data, scale) => { total, cues, draw(c, ms) } ---------- */

    const W = 360, H = 420, MID = W / 2;
    const desk = scale => sheetOf(W, H, scale, c => deskTop(c, W, H));
    const lay = (c, sheet) => c.drawImage(sheet.canvas, 0, 0, sheet.width, sheet.height);

    const scenes = {
        // The sealed envelope opens and the score is written on the report.
        report(data, scale) {
            let wide = 0; const back = desk(scale), color = "#641c9b", inside = sheetOf(214, 250, scale, c => {
                paper(c, 214, 250, 2); write(c, "SpeakUp", 107, 26, { size: 17, weight: 800, latin: true }); write(c, tr("Interview report"), 107, 44, { size: 9.5, color: SOFT, max: 180 });
                c.strokeStyle = "#d6bfe3"; c.setLineDash([3, 3]); c.beginPath(); c.moveTo(16, 57); c.lineTo(198, 57); c.stroke(); c.setLineDash([]);
                write(c, data.title, 107, 74, { size: 11.5, weight: 700, max: 180 }); write(c, tr("Overall score"), 107, 96, { size: 10, color: SOFT });
                for (let i = 0; i < 6; i++) { c.fillStyle = "#d6daea"; c.fillRect(20, 184 + i * 9, 174 * (.6 + noise(i + 2) * .4), 3); }
            });
            const score = sheetOf(190, 70, scale, c => { wide = write(c, data.detail, 95, 36, { size: 48, weight: 900, color, latin: true }); });
            const WRITE = 2250;
            return {
                total: 3500, cues: [{ at: 0, type: "slide" }, { at: 620, type: "tear" }, { at: 1500, type: "lay" }],
                draw(c, ms) {
                    lay(c, back);
                    const y = mix(H + 40, 236, out(span(ms, 0, 480))), crack = smooth(span(ms, 620, 420)), flap = Math.cos(smooth(span(ms, 850, 480)) * Math.PI), rise = smooth(span(ms, 1350, 750)), leave = smooth(span(ms, 1900, 450));
                    if (leave < 1) envelopeBack(c, MID, y + leave * 260, flap);
                    if (rise > 0) {
                        c.save(); if (leave <= 0) { c.beginPath(); c.rect(0, 0, W, y + EH - 4); c.clip(); }
                        const top = mix(y + 70, 200, rise); put(c, inside, MID, top, { angle: -.025 * leave, scale: mix(.96, 1.12, leave), lift: 4 + leave * 5 });
                        if (leave >= 1) {
                            const written = smooth(span(ms, WRITE, 900)), left = 95 - wide / 2 - 6, x = left + (wide + 12) * written;
                            c.save(); c.translate(MID, top); c.rotate(-.025); c.scale(1.12, 1.12);
                            c.save(); c.beginPath(); c.rect(left - 95, -20, (wide + 12) * written, 80); c.clip(); c.drawImage(score.canvas, -95, -20, 190, 70); c.restore();
                            if (written > 0 && written < 1) pen(c, x - 95, 16 + Math.sin(written * 24) * 17, color);
                            if (written >= 1) { const line = out(span(ms, WRITE + 900, 220)); c.strokeStyle = color; c.lineWidth = 3; c.lineCap = "round"; c.beginPath(); c.moveTo(-wide / 2, 46); c.quadraticCurveTo(0, 41, -wide / 2 + wide * line, 45); c.stroke(); }
                            c.restore();
                        }
                        c.restore();
                    }
                    if (leave < 1) { envelopeFront(c, MID, y + leave * 260); if (flap >= 0) { envelopeFlap(c, MID, y, flap); if (crack < 1) seal(c, MID, y + 84, 20, crack); } }
                }
            };
        },

        // The CV is folded into an envelope, sealed and sent.
        apply(data, scale) {
            const back = desk(scale), cv = sheetOf(200, 256, scale, c => cvPage(c, 200, 256));
            const SHUT = 1750, SEAL = 2250, FLY = 2750;
            return {
                total: 3650, cues: [{ at: 250, type: "lay" }, { at: 620, type: "lay" }, { at: 1000, type: "slide" }, { at: SEAL, type: "stamp" }, { at: FLY, type: "tear" }],
                draw(c, ms) {
                    c.save(); c.translate(0, knock(ms, SEAL)); lay(c, back);
                    const first = smooth(span(ms, 200, 380)), second = smooth(span(ms, 580, 380)), arrive = out(span(ms, 950, 450)), into = smooth(span(ms, 1300, 450)), close = smooth(span(ms, SHUT, 380));
                    const fly = span(ms, FLY, 850), y = mix(H + 100, 232, arrive), third = 256 / 3, piece = cv.canvas.height / 3;
                    c.save();
                    if (fly > 0) { const go = fly * fly; c.translate(MID + go * 330, 300 - go * 420 - Math.sin(fly * Math.PI) * 20); c.rotate(-go * .5); c.scale(1 - go * .45, 1 - go * .45); c.translate(-MID, -300); }
                    if (arrive > 0) envelopeBack(c, MID, y, close > .5 ? 1 - .001 : -Math.cos(close * Math.PI));
                    if (into < 1) {
                        c.save(); if (into > 0) { c.beginPath(); c.rect(0, 0, W, y + EH - 6); c.clip(); }
                        const place = mix(mix(205, 130, arrive), y + 70, into);
                        c.translate(MID, place);
                        shadow(c, 9, 5, () => c.drawImage(cv.canvas, 0, piece, cv.canvas.width, piece, -100, -third / 2, 200, third));
                        // Bottom third folds up, then the top third folds over it.
                        const fold = (part, turn, side) => {
                            const flat = Math.cos(turn * Math.PI), tall = third * Math.abs(flat); if (tall < 1) return;
                            const edge = side * third / 2, top = side * flat > 0 ? edge : edge - tall;
                            c.save();
                            if (flat > 0) c.drawImage(cv.canvas, 0, part * piece, cv.canvas.width, piece, -100, top, 200, tall);
                            else { c.fillStyle = "#f1ecfa"; c.fillRect(-100, top, 200, tall); }
                            c.fillStyle = `rgba(60,30,70,${(.22 * Math.sin(turn * Math.PI) + (flat < 0 ? .04 : 0)).toFixed(3)})`; c.fillRect(-100, top, 200, tall); c.restore();
                        };
                        fold(2, first, 1); fold(0, second, -1);
                        c.restore();
                    }
                    if (arrive > 0) {
                        envelopeFront(c, MID, y);
                        if (close > .5) envelopeFlap(c, MID, y, -Math.cos(close * Math.PI));
                        write(c, data.detail, MID, y + 128, { size: 11, weight: 700, color: "#664d73", max: 190 });
                        if (ms >= SEAL) seal(c, MID, y + 84, 20);
                    }
                    c.restore();
                    if (fly > 0) { c.strokeStyle = `rgba(255,243,194,${(.55 * (1 - fly)).toFixed(2)})`; c.lineWidth = 2; c.setLineDash([7, 7]); c.beginPath(); c.moveTo(MID - 40, 330); c.quadraticCurveTo(MID + 60, 300, MID + fly * fly * 330 - 40, 330 - fly * fly * 420); c.stroke(); }
                    const height = pressing(ms, SEAL); if (height !== null) stamper(c, MID, y + 82, height, .55);
                    c.restore();
                }
            };
        },

        // An answer comes back: the employer changed the application's stage.
        reply(data, scale) {
            const back = desk(scale), mark = imprint(data.stamp, PURPLE, scale, 21, 190), HIT = 1250;
            const front = sheetOf(280, 172, scale, c => {
                box(c, 0, 0, 280, 172, 6, gradient(c, 0, 0, 0, 172, [[0, "#fbeafb"], [1, "#edc1ef"]]));
                for (let x = -10; x < 290; x += 22) { c.fillStyle = CREAM; c.fillRect(x, 0, 9, 5); c.fillRect(x, 167, 9, 5); c.fillStyle = "#641c9b"; c.fillRect(x + 11, 0, 9, 5); c.fillRect(x + 11, 167, 9, 5); }
                box(c, 226, 16, 38, 44, 2, "#ffffff"); box(c, 230, 20, 30, 36, 1, "#641c9b"); write(c, "S", 245, 39, { size: 20, weight: 900, color: "#fff3c2", latin: true });
                write(c, data.detail, 20, 30, { size: 13, weight: 800, align: "left", max: 190 }); write(c, data.title, 20, 49, { size: 10.5, color: SOFT, align: "left", max: 190 });
            });
            return {
                total: 2100, cues: [{ at: 0, type: "slide" }, { at: 640, type: "lay" }, { at: HIT, type: "stamp" }],
                draw(c, ms) {
                    c.save(); c.translate(0, knock(ms, HIT)); lay(c, back);
                    const come = out(span(ms, 0, 750));
                    put(c, front, mix(-170, MID, come), mix(40, 215, come), { angle: mix(-.7, -.03, come), scale: mix(1.25, 1.05, come), lift: mix(26, 5, come) });
                    if (ms >= HIT) inkOn(c, mark, MID, 250, -.08);
                    const height = pressing(ms, HIT); if (height !== null) stamper(c, MID, 250, height, 1.15);
                    c.restore();
                }
            };
        },

        // Calendar pages turn to the day, and that page becomes the session ticket.
        booking(data, scale) {
            const back = desk(scale), date = new Date(data.at), language = arabic() ? "ar-JO" : "en-US", say = options => new Intl.DateTimeFormat(language, options).format(date);
            const leaf = (day, month, weekday) => sheetOf(190, 200, scale, c => {
                paper(c, 190, 200, 4); c.fillStyle = "#641c9b"; c.fillRect(0, 0, 190, 44); write(c, month, 95, 23, { size: 15, weight: 800, color: "#fff", max: 170 });
                write(c, day, 95, 112, { size: 74, weight: 900, latin: true }); write(c, weekday, 95, 172, { size: 13, color: SOFT, max: 170 });
            });
            const before = offset => { const other = new Date(date); other.setDate(other.getDate() - offset); const f = options => new Intl.DateTimeFormat(language, options).format(other); return leaf(f({ day: "numeric" }), f({ month: "long", year: "numeric" }), f({ weekday: "long" })); };
            const day = before(0), earlier = [before(1), before(2), before(3)];
            const ticket = sheetOf(290, 178, scale, c => {
                paper(c, 290, 178, 5); c.fillStyle = "#641c9b"; c.fillRect(0, 0, 290, 30); write(c, tr("SESSION TICKET"), 14, 16, { size: 11, weight: 800, color: "#fff3c2", align: "left", max: 170 }); write(c, "SpeakUp", 276, 16, { size: 12, weight: 800, color: "#fff", align: "right", latin: true });
                const [edge, align] = arabic() ? [200, "right"] : [16, "left"];
                write(c, data.title, edge, 54, { size: 16, weight: 800, align, max: 180 }); write(c, data.detail, edge, 74, { size: 10.5, color: SOFT, align, max: 180 });
                write(c, say({ weekday: "short", day: "numeric", month: "short", year: "numeric" }), edge, 100, { size: 12, weight: 700, align, max: 180 }); write(c, say({ hour: "numeric", minute: "2-digit" }), edge, 119, { size: 12, weight: 700, align, max: 180 });
                c.strokeStyle = "#d6bfe3"; c.setLineDash([4, 4]); c.beginPath(); c.moveTo(216, 34); c.lineTo(216, 178); c.stroke(); c.setLineDash([]);
                for (let y = 44; y < 164;) { const bar = 1 + Math.floor(noise(y) * 3); c.fillStyle = INK; c.fillRect(234, y, 38, bar); y += bar + 1 + noise(y + 9) * 2; }
                c.globalCompositeOperation = "destination-out"; for (const [x, y] of [[216, 30], [216, 178], [0, 104], [290, 104]]) { c.beginPath(); c.arc(x, y, 8, 0, 7); c.fill(); }
            });
            const mark = imprint("REQUEST SENT", PURPLE, scale, 15, 170), RIP = 1150, HIT = 2550;
            return {
                total: 3300, cues: [0, 260, 520].map(at => ({ at: at + 150, type: "lay" })).concat({ at: RIP, type: "tear" }, { at: 1950, type: "lay" }, { at: HIT, type: "stamp" }),
                draw(c, ms) {
                    c.save(); c.translate(0, knock(ms, HIT)); lay(c, back);
                    const y = 205, gone = smooth(span(ms, RIP + 250, 450)), turn = span(ms, RIP + 200, 700), rip = smooth(span(ms, RIP, 260));
                    c.save(); c.globalAlpha = 1 - gone; c.translate(0, gone * 160);
                    shadow(c, 14, 8, () => box(c, MID - 102, y - 112, 204, 222, 8, "#7526dc")); box(c, MID - 95, y - 100, 190, 206, 2, "#e8ebf6");
                    c.restore();
                    if (turn < .5) put(c, day, MID + rip * 8, y + rip * 14, { angle: rip * .07, lift: 2 + rip * 10 });
                    // The earlier days lift from the bottom and flutter off.
                    for (let i = earlier.length - 1; i >= 0; i--) {
                        const go = span(ms, 100 + (2 - i) * 260, 620); if (go >= 1) continue;
                        c.save(); c.translate(MID + go * go * (i % 2 ? -190 : 210), y - 100 - go * go * 210); c.rotate((i % 2 ? -1 : 1) * go * .9); c.scale(1, 1 - Math.sin(go * Math.PI) * .45); c.globalAlpha = 1 - go ** 4;
                        shadow(c, 6 + go * 14, 3 + go * 12, () => c.drawImage(earlier[i].canvas, -95, 0, 190, 200)); c.restore();
                    }
                    if (turn < 1 && ms > RIP) for (let i = 0; i < 12; i++) { const life = span(ms, RIP, 500); c.fillStyle = `rgba(255,248,235,${1 - life})`; c.fillRect(MID - 95 + i * 17, y - 98 + life * life * 60 - Math.sin(life * 3) * 14 * noise(i), 2.4, 2.4); }
                    if (turn >= .5) {
                        const open = out((turn - .5) * 2);
                        c.save(); c.translate(MID, 210); c.rotate(mix(.07, -.035, open)); c.scale(Math.max(.02, open) * 1.05, 1.05); shadow(c, 12, 6, () => c.drawImage(ticket.canvas, -145, -89, 290, 178)); c.restore();
                    } else if (turn > .3) { c.fillStyle = "#ffffff10"; c.fillRect(0, 0, W, H); }
                    if (ms >= HIT) inkOn(c, mark, 144, 275, -.05);
                    const height = pressing(ms, HIT); if (height !== null) stamper(c, 144, 275, height, 1.05);
                    c.restore();
                }
            };
        },

        // The page is crumpled and thrown into the wire bin.
        crumple(data, scale) {
            const page = sheetOf(190, 246, scale, c => cvPage(c, 190, 246, data.title)), ball = sheetOf(80, 80, scale, c => {
                c.translate(40, 40); c.beginPath(); for (let i = 0; i < 17; i++) { const a = i / 17 * Math.PI * 2, r = 31 + noise(i + 3) * 8; c.lineTo(Math.cos(a) * r, Math.sin(a) * r); } c.closePath();
                const round = c.createRadialGradient(-12, -14, 3, 0, 0, 40); round.addColorStop(0, "#ffffff"); round.addColorStop(.6, "#ece6f7"); round.addColorStop(1, "#a99bc4"); c.fillStyle = round; c.fill(); c.clip();
                for (let i = 0; i < 26; i++) { c.fillStyle = i % 3 ? "#5b3f6b1c" : "#ffffff8c"; c.beginPath(); for (let p = 0; p < 3; p++) c.lineTo((noise(i * 3 + p) - .5) * 84, (noise(i * 5 + p + 60) - .5) * 84); c.fill(); }
                for (let i = 0; i < 9; i++) { c.strokeStyle = "#8f6fb070"; c.lineWidth = 1.6; const x = (noise(i + 90) - .5) * 50, y = (noise(i + 120) - .5) * 50; c.beginPath(); c.moveTo(x, y); c.lineTo(x + 13, y + (noise(i) - .5) * 8); c.stroke(); }
            });
            const TOSS = 1150, LANDED = TOSS + 640, bin = [268, 300];
            const wire = (c, front) => {
                c.save(); c.translate(...bin); c.strokeStyle = front ? "#c9b6da" : "#6f5a85"; c.lineWidth = front ? 1.6 : 1.2;
                for (let i = 0; i <= 10; i++) { const t = i / 10 - .5; c.beginPath(); c.moveTo(t * 104, 0); c.lineTo(t * 78, 88); c.stroke(); }
                for (let i = 1; i < 5; i++) { const w = mix(104, 78, i / 5) / 2; c.beginPath(); c.ellipse(0, i * 17.6, w, 7, 0, front ? 0 : Math.PI, front ? Math.PI : Math.PI * 2); c.stroke(); }
                c.lineWidth = 4; c.strokeStyle = front ? "#e9ddf3" : "#8a4fc4"; c.beginPath(); c.ellipse(0, 0, 53, 10, 0, front ? 0 : Math.PI, front ? Math.PI : Math.PI * 2); c.stroke();
                if (front) { c.beginPath(); c.ellipse(0, 88, 39, 7, 0, 0, Math.PI); c.stroke(); } c.restore();
            };
            return {
                total: 2350, cues: [{ at: 250, type: "settle" }, { at: 600, type: "settle" }, { at: TOSS, type: "lay" }, { at: LANDED, type: "slide" }],
                draw(c, ms) {
                    c.fillStyle = HEADER; c.fillRect(0, 0, W, H); rings(c, W, W * .62); c.fillStyle = "#1b062c"; c.fillRect(0, H * .86, W, H * .14);
                    c.fillStyle = "#12051f66"; c.beginPath(); c.ellipse(bin[0], bin[1] + 92, 54, 9, 0, 0, 7); c.fill();
                    const crush = span(ms, 250, 750), toss = span(ms, TOSS, 640), rest = span(ms, LANDED, 420), x = mix(128, bin[0], toss), y = ms < LANDED ? mix(190, bin[1] + 58, toss * toss) - Math.sin(toss * Math.PI) * 120 : bin[1] + 58 - Math.abs(Math.sin(rest * Math.PI * 2)) * 12 * (1 - rest);
                    wire(c, false);
                    if (crush < 1) {
                        // Squeezed in three grips, each leaving more creases.
                        const grip = (Math.floor(crush * 3) + smooth(crush * 3 % 1)) / 3, wide = mix(190, 74, grip), tall = mix(246, 74, grip);
                        c.save(); c.translate(128, 190); c.rotate(Math.sin(grip * 7) * .1 * grip); c.beginPath();
                        for (let i = 0; i < 28; i++) {
                            const a = i / 28 * Math.PI * 2, flat = Math.max(Math.abs(Math.cos(a)), Math.abs(Math.sin(a))), r = mix(1 / flat, 1, grip) * (1 - noise(i + 8) * .22 * Math.sin(grip * Math.PI) - noise(i + 31) * .08 * grip);
                            c.lineTo(Math.cos(a) * r * wide / 2, Math.sin(a) * r * tall / 2);
                        }
                        c.closePath(); shadow(c, 12, 8, () => { c.fillStyle = "#ece6f7"; c.fill(); }); c.clip(); c.drawImage(page.canvas, -wide / 2 - 4, -tall / 2 - 4, wide + 8, tall + 8);
                        for (let i = 0; i < 24 * grip; i++) { c.fillStyle = i % 3 ? "#4a2d5c24" : "#ffffff80"; c.beginPath(); for (let p = 0; p < 3; p++) c.lineTo((noise(i * 3 + p) - .5) * wide * 1.2, (noise(i * 5 + p + 60) - .5) * tall * 1.2); c.fill(); }
                        c.restore();
                    } else put(c, ball, x, y, { angle: toss * 7, scale: 1 - toss * .12, lift: 4 });
                    wire(c, true);
                }
            };
        },

        // Hired: the offer is signed with a flourish and stamped.
        hired(data, scale) {
            const back = desk(scale), page = sheetOf(230, 300, scale, c => {
                paper(c, 230, 300, 6); c.lineWidth = 1; box(c, 9, 9, 212, 282, 3, null, "#d6bfe3"); write(c, "SpeakUp", 115, 34, { size: 16, weight: 800, latin: true }); write(c, tr("WELCOME TO THE TEAM"), 115, 55, { size: 10.5, weight: 800, color: "#641c9b", max: 190 });
                write(c, data.title, 115, 88, { size: 19, weight: 800, max: 190 }); write(c, data.detail, 115, 110, { size: 11.5, color: SOFT, max: 190 });
                for (let i = 0; i < 7; i++) { c.fillStyle = "#d6daea"; c.fillRect(26, 134 + i * 9, 178 * (.66 + noise(i + 11) * .34), 3); }
                c.fillStyle = "#8f7a9c"; c.fillRect(26, 250, 110, 1);
            });
            const path = Array.from({ length: 90 }, (_, i) => { const t = i / 89; return [t * 92 + Math.sin(t * 19) * 8, Math.sin(t * 25) * 13 * (1 - t * .75) - t * 4]; });
            const mark = imprint("HIRED", GREEN, scale, 22, 150), HIT = 2350;
            return {
                total: 3150, cues: [{ at: 0, type: "slide" }, { at: 450, type: "lay" }, { at: HIT, type: "stamp" }],
                draw(c, ms) {
                    c.save(); c.translate(0, knock(ms, HIT)); lay(c, back);
                    const come = out(span(ms, 0, 600)), y = mix(H + 170, 208, come), sign = smooth(span(ms, 800, 1050)); put(c, page, MID, y, { angle: mix(.2, -.02, come), scale: 1.08, lift: 5 });
                    c.save(); c.translate(MID, y); c.rotate(-.02); c.scale(1.08, 1.08); c.translate(-115 + 34, -150 + 238);
                    const drawn = Math.floor(sign * 89); c.strokeStyle = "#641c9b"; c.lineCap = c.lineJoin = "round"; c.lineWidth = 1.9; c.beginPath(); for (let i = 0; i <= drawn && sign > 0; i++) c.lineTo(...path[i]); c.stroke();
                    if (sign > 0 && sign < 1) pen(c, ...path[drawn], "#641c9b"); c.restore();
                    if (ms >= HIT) inkOn(c, mark, MID + 58, 316, -.14);
                    const height = pressing(ms, HIT); if (height !== null) stamper(c, MID + 58, 316, height, .85);
                    c.restore();
                }
            };
        }
    };

    /* Small scenes for things people do many times in a row: they sit in a corner and never block the page. */
    const MW = 250, MH = 170;
    const corners = {
        pin(data, scale) {
            const board = sheetOf(MW, MH, scale, c => {
                box(c, 0, 0, MW, MH, 14, HEADER); box(c, 8, 8, MW - 16, MH - 16, 8, "#e3e6ff"); c.fillStyle = "#7526dc3d";
                for (let x = 20; x < MW - 10; x += 14) for (let y = 20; y < MH - 10; y += 14) { c.beginPath(); c.arc(x, y, 1.1, 0, 7); c.fill(); }
            });
            const card = sheetOf(172, 92, scale, c => { paper(c, 172, 92, 7); c.fillStyle = "#641c9b"; c.fillRect(0, 0, 5, 92); write(c, data.title, 86, 42, { size: 13.5, weight: 800, max: 148 }); write(c, data.detail, 86, 63, { size: 10.5, color: SOFT, max: 148 }); });
            const HIT = 720;
            return {
                total: 1200, cues: [{ at: 300, type: "lay" }, { at: HIT, type: "stamp" }],
                draw(c, ms) {
                    lay(c, board); const come = out(span(ms, 80, 420)), swing = ms > HIT ? Math.exp(-(ms - HIT) / 170) * Math.sin((ms - HIT) / 45) * .05 : 0;
                    c.save(); c.translate(MW / 2, 46); c.rotate(mix(.35, -.03, come) + swing); put(c, card, 0, mix(-150, 40, come), { scale: mix(1.3, 1, come), lift: mix(20, 4, come) }); c.restore();
                    const push = span(ms, HIT - 260, 260) ** 2; if (push > 0) {
                        const height = 1 - push, x = MW / 2 + height * 34, y = 48 - height * 60; c.fillStyle = "#12051f55"; c.beginPath(); c.ellipse(MW / 2 + 6 + height * 20, 54 + height * 16, 8, 4, .4, 0, 7); c.fill();
                        c.strokeStyle = "#d9d4de"; c.lineWidth = 2; c.beginPath(); c.moveTo(MW / 2 + height * 20, 50 - height * 34); c.lineTo(x, y); c.stroke();
                        const head = c.createRadialGradient(x - 3, y - 4, 1, x, y, 9); head.addColorStop(0, "#edc1ef"); head.addColorStop(.5, "#a02bb0"); head.addColorStop(1, "#641c9b"); c.fillStyle = head; c.beginPath(); c.arc(x, y, 8.5, 0, 7); c.fill();
                    }
                }
            };
        },
        stage(data, scale) {
            const back = sheetOf(MW, MH, scale, c => { box(c, 0, 0, MW, MH, 14, "#2b0e43"); c.lineWidth = 1; c.setLineDash([5, 4]); box(c, 7, 7, MW - 14, MH - 14, 9, null, "#edc1ef4d"); });
            const folder = sheetOf(206, 124, scale, c => {
                c.fillStyle = "#cf97d6"; c.beginPath(); c.roundRect(0, 14, 206, 110, 6); c.fill(); c.beginPath(); c.roundRect(10, 0, 84, 26, 6); c.fill(); c.fillStyle = "#ffffff"; c.fillRect(8, 18, 190, 20);
                box(c, 0, 26, 206, 98, 6, gradient(c, 0, 26, 0, 124, [[0, "#fbe6fb"], [1, "#edc1ef"]])); write(c, data.title, 103, 46, { size: 13.5, weight: 800, max: 182 }); write(c, data.detail, 103, 63, { size: 10, color: "#664d73", max: 182 });
            });
            const mark = imprint(data.stamp, PURPLE, scale, 16, 160), HIT = 800;
            return {
                total: 1500, cues: [{ at: 100, type: "lay" }, { at: HIT, type: "stamp" }],
                draw(c, ms) {
                    c.save(); c.translate(0, knock(ms, HIT) * .6); lay(c, back); const come = out(span(ms, 0, 420)); put(c, folder, MW / 2, mix(MH + 80, 84, come), { angle: -.02 });
                    if (ms >= HIT) inkOn(c, mark, MW / 2, 121, -.06); const height = pressing(ms, HIT); if (height !== null) stamper(c, MW / 2, 121, height, .72); c.restore();
                }
            };
        }
    };

    /* While the CV is being read. The marks fall on random lines; they are not findings. */
    const LW = 300, LH = 330;
    function reading(name, scale) {
        const back = sheetOf(LW, LH, scale, c => deskTop(c, LW, LH)), cv = sheetOf(196, 256, scale, c => cvPage(c, 196, 256, name)), CYCLE = 5200;
        return (c, total) => {
            const round = Math.floor(total / CYCLE), ms = total % CYCLE, left = LW / 2 - 98, top = LH / 2 - 128, fade = 1 - span(ms, 4750, 400);
            lay(c, back); put(c, cv, LW / 2, LH / 2, { lift: 5 });
            c.save(); c.translate(left, top); c.globalAlpha = fade; c.lineCap = "round";
            const line = slot => 78 + Math.floor(noise(round * 5 + slot) * 3) * 16 + slot * 52;
            const circle = smooth(span(ms, 2150, 700)), tick = smooth(span(ms, 3050, 380)), glow = smooth(span(ms, 3650, 650)), cy = line(0), ty = line(1), gy = line(2);
            if (glow > 0) { c.save(); c.globalCompositeOperation = "multiply"; c.fillStyle = "#edc1ef"; c.fillRect(13, gy - 5, 140 * glow, 11); c.restore(); }
            c.lineWidth = 2.2; c.strokeStyle = RED; c.beginPath(); for (let i = 0; i <= 40 * circle && circle > 0; i++) { const a = i / 40 * Math.PI * 2.15 - 2; c.lineTo(80 + Math.cos(a) * (62 + i * .12), cy + Math.sin(a) * (12 + i * .07)); } c.stroke();
            const check = [[166, ty], [172, ty + 8], [186, ty - 10]]; c.strokeStyle = GREEN; c.lineWidth = 3.4; c.beginPath(); if (tick > 0) { c.moveTo(...check[0]); const a = clamp(tick / .35), b = clamp((tick - .35) / .65); c.lineTo(mix(166, 172, a), mix(ty, ty + 8, a)); if (b > 0) c.lineTo(mix(172, 186, b), mix(ty + 8, ty - 10, b)); } c.stroke();
            c.globalAlpha = 1;
            if (circle > 0 && circle < 1) { const a = circle * Math.PI * 2.15 - 2; pen(c, 80 + Math.cos(a) * 64, cy + Math.sin(a) * 13, RED); }
            else if (tick > 0 && tick < 1) pen(c, mix(166, 186, tick), ty + (tick < .35 ? tick * 20 : 8 - tick * 16), GREEN);
            else if (glow > 0 && glow < 1) pen(c, 13 + 140 * glow, gy, "#a02bb0");
            const sweep = span(ms, 100, 1900); if (sweep > 0 && sweep < 1) {
                const y = mix(-14, 262, smooth(sweep < .5 ? sweep * 2 : 2 - sweep * 2)); c.globalCompositeOperation = "screen";
                c.fillStyle = gradient(c, 0, y - 34, 0, y + 34, [[0, "#b98cff00"], [.5, "#c9a5ffb0"], [1, "#b98cff00"]]); c.fillRect(-6, y - 34, 208, 68); c.globalCompositeOperation = "source-over"; box(c, -14, y - 2, 224, 4, 2, "#f3e8ff");
            }
            c.restore();
        };
    }

    /* The lost page: every drawer is opened in turn, and papers come out. */
    function searching(scale) {
        const CW = 380, CH = 350;
        return (c, total) => {
            c.clearRect(0, 0, CW, CH); c.save(); c.translate(0, 40); const beat = 1500, turn = Math.floor(total / beat), ms = total % beat, active = [0, 2, 1][turn % 3];
            shadow(c, 24, 12, () => box(c, 50, 8, 280, 288, 12, gradient(c, 0, 8, 0, 296, [[0, "#8a4fc4"], [.1, "#641c9b"], [1, "#3a0f5e"]])));
            for (let i = 0; i < 3; i++) {
                const pull = i === active ? Math.sin(clamp(ms / 1200) * Math.PI) ** .6 : 0, y = 22 + i * 91, grow = pull * 16;
                box(c, 62, y, 256, 82, 6, "#150820");
                if (pull > .02) {
                    for (let p = 0; p < 6; p++) { const up = pull * (20 + noise(p + turn) * 16); c.save(); c.translate(96 + p * 37, y + 32 - up); c.rotate((noise(p + turn * 3) - .5) * .25); c.fillStyle = p % 2 ? "#ffffff" : "#e8ebf6"; c.fillRect(-20, 0, 40, 50); c.fillStyle = "#d6daea"; for (let l = 0; l < 3; l++) c.fillRect(-14, 8 + l * 7, 28 - l * 5, 2.5); c.restore(); }
                }
                shadow(c, 6 + grow, 3 + grow * .7, () => box(c, 62 - grow * .6, y + grow * 1.1, 256 + grow * 1.2, 82, 7, gradient(c, 0, y, 0, y + 90, [[0, "#fbeafb"], [.15, "#edc1ef"], [1, "#cf97d6"]])));
                box(c, 150, y + 16 + grow * 1.1, 80, 24, 3, "#ffffff", "#b57fbd"); write(c, ["A – I", "J – R", "S – Z"][i], 190, y + 29 + grow * 1.1, { size: 11, weight: 800, latin: true });
                box(c, 160, y + 53 + grow * 1.1, 60, 11, 5, gradient(c, 0, y + 53, 0, y + 70, [[0, "#641c9b"], [1, "#3a0f5e"]]));
                // One sheet flies out, and it is not the right one.
                if (i === active && ms > 350) { const fly = span(ms, 350, 1100), side = turn % 2 ? 1 : -1; c.save(); c.globalAlpha = 1 - fly ** 3; c.translate(190 + side * fly * 150, y + 10 - Math.sin(fly * Math.PI) * 60 + fly * 50); c.rotate(side * fly * 2.4); c.scale(1, Math.max(.15, Math.abs(Math.cos(fly * 7)))); c.fillStyle = "#ffffff"; c.fillRect(-19, -25, 38, 50); write(c, "?", 0, 0, { size: 26, weight: 900, color: PURPLE, latin: true }); c.restore(); }
            }
            c.restore();
        };
    }

    /* ---------- playing ---------- */

    const ratio = () => Math.min(3, Math.max(2, devicePixelRatio || 1));
    function stage(canvas, width, height) { const scale = ratio(); canvas.width = width * scale; canvas.height = height * scale; const c = canvas.getContext("2d"); return { c, scale, reset() { c.setTransform(scale, 0, 0, scale, 0, 0); } }; }

    function run(canvas, width, height, build, onEnd) {
        const { c, scale, reset } = stage(canvas, width, height), scene = build(scale), sound = window.SpeakUpInvoiceSound;
        let frame = 0, now = 0, ended = false; const started = performance.now();
        const paint = ms => { reset(); c.clearRect(0, 0, width, height); scene.draw(c, ms); };
        const end = () => { if (ended) return; ended = true; cancelAnimationFrame(frame); now = scene.total; paint(now); onEnd(); };
        const step = time => { now = Math.max(0, time - started); if (now >= scene.total) { end(); return; } paint(now); frame = requestAnimationFrame(step); };
        const listen = () => { if (!ended) sound?.start(scene.cues, () => now); };
        paint(0); frame = requestAnimationFrame(step); listen();
        return { listen, skip() { sound?.stop(); end(); }, stop() { ended = true; cancelAnimationFrame(frame); sound?.stop(); } };
    }

    function full(data) {
        const dialog = document.createElement("dialog"); dialog.className = "paper-scene"; dialog.setAttribute("translate", "no"); dialog.setAttribute("aria-labelledby", "paper-scene-note");
        dialog.innerHTML = '<canvas aria-hidden="true"></canvas><button type="button" class="paper-scene__sound"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 9.5v5h3.5L12 18.5v-13L7.5 9.5z"/><path class="is-on" d="M15 9a4 4 0 0 1 0 6M17.5 6.5a8 8 0 0 1 0 11"/><path class="is-off" d="m15.5 9.5 5 5m0-5-5 5"/></svg></button><p id="paper-scene-note"></p><button type="button" class="paper-scene__close"></button>';
        const [speaker, close] = dialog.querySelectorAll("button"), sound = window.SpeakUpInvoiceSound; let timer;
        dialog.querySelector("p").textContent = tr(data.message); close.textContent = tr("Continue");
        document.body.append(dialog); dialog.showModal(); close.focus();
        const player = run(dialog.querySelector("canvas"), W, H, scale => scenes[data.kind](data, scale), () => { timer = setTimeout(() => dialog.close(), data.kind === "crumple" ? 700 : 2200); });
        const label = () => { speaker.setAttribute("aria-pressed", String(sound.enabled)); speaker.setAttribute("aria-label", tr("Sound")); };
        if (sound) { label(); speaker.addEventListener("click", () => { sound.enabled = !sound.enabled; label(); if (sound.enabled) player.listen(); }); } else speaker.remove();
        dialog.querySelector("canvas").addEventListener("click", player.skip); close.addEventListener("click", () => dialog.close());
        dialog.addEventListener("click", event => { if (event.target === dialog) dialog.close(); });
        dialog.addEventListener("close", () => { clearTimeout(timer); player.stop(); dialog.remove(); });
    }

    function corner(data) {
        const holder = document.createElement("div"); holder.className = "paper-corner"; holder.setAttribute("aria-hidden", "true"); holder.append(document.createElement("canvas")); document.body.append(holder);
        const leave = () => { holder.classList.add("is-leaving"); setTimeout(() => holder.remove(), 350); };
        const player = run(holder.firstChild, MW, MH, scale => corners[data.kind](data, scale), () => setTimeout(leave, 900));
        holder.addEventListener("click", () => { player.stop(); leave(); });
    }

    function play(data) {
        if (reduced.matches || document.querySelector(".paper-scene[open]")) return;
        if (Object.hasOwn(corners, data.kind)) corner(data);
        else if (Object.hasOwn(scenes, data.kind) && typeof HTMLDialogElement === "function") full(data);
    }

    // Repeats until stop() is called. With reduced motion it shows one still frame.
    function loop(canvas, kind, name) {
        const size = kind === "reading" ? [LW, LH] : [380, 350], { c, scale, reset } = stage(canvas, ...size), draw = kind === "reading" ? reading(name, scale) : searching(scale);
        let frame = 0; const started = performance.now();
        const step = time => { reset(); draw(c, Math.max(0, time - started)); frame = requestAnimationFrame(step); };
        if (reduced.matches) { reset(); draw(c, 0); } else frame = requestAnimationFrame(step);
        return () => cancelAnimationFrame(frame);
    }

    const memory = {
        read(key) { try { return JSON.parse(localStorage.getItem(key)) ?? {}; } catch { return {}; } },
        write(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* private mode */ } }
    };

    // Plays only for good news the person has not seen on this device yet.
    function applicationNews() {
        const rows = [...document.querySelectorAll("[data-application]")]; if (!rows.length) return null;
        const seen = memory.read("speakup-application-states"); let news = null;
        for (const row of rows) {
            const { application, applicationState: state, applicationLabel: stamp, applicationTitle: title, applicationCompany: detail } = row.dataset;
            if (!news && seen[application] && seen[application] !== state && ["screening", "interview", "offer", "hired"].includes(state)) news = { kind: "reply", message: "Your application has a new update.", title, detail, stamp };
            seen[application] = state;
        }
        memory.write("speakup-application-states", seen); return news;
    }
    function firstReport() {
        const report = document.querySelector("[data-report-scene]"); if (!report) return null;
        const seen = memory.read("speakup-opened-reports"), id = report.dataset.reportScene; if (seen[id]) return null;
        seen[id] = 1; memory.write("speakup-opened-reports", seen);
        return { kind: "report", message: "Your interview report is ready.", title: tr(report.dataset.reportTitle), detail: report.dataset.reportScore };
    }

    window.SpeakUpPaper = { play, loop };
    async function begin() {
        const sent = document.querySelector("[data-paper-scene]"), news = applicationNews();
        const data = sent ? JSON.parse(sent.textContent) : firstReport() ?? news, lost = document.querySelector("[data-paper-search]");
        if (!data && !lost) return;
        await Promise.race([document.fonts.ready, new Promise(done => setTimeout(done, 900))]);
        if (lost) loop(lost, "searching"); if (data) play(data);
    }
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", begin, { once: true }); else begin();
})();
