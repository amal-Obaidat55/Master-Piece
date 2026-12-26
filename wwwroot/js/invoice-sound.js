/* Card terminal, printer, stamp and shredder sounds, made in the browser so there are no audio files to load.
   A cue is { at, type, length? } in scene milliseconds. The card terminal is heard unless the person
   turned sound off; every other scene stays silent until it is turned on. */
(() => {
    "use strict";
    if (window.SpeakUpInvoiceSound) return; // two parts of a page may ask for it
    const KEY = "speakup-invoice-sound";
    let context, master, run = 0;
    const read = () => { try { return localStorage.getItem(KEY); } catch { return null; } };
    let choice = read(); // "on", "off" or not chosen yet

    const noises = new WeakMap();
    function noise(ctx) {
        if (!noises.has(ctx)) noises.set(ctx, makeNoise(ctx));
        return noises.get(ctx);
    }
    function makeNoise(ctx) {
        const buffer = ctx.createBuffer(1, ctx.sampleRate * 2, ctx.sampleRate), data = buffer.getChannelData(0);
        for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
        return buffer;
    }

    // Plays every cue that is not over yet, measured from the scene time "from".
    function schedule(ctx, output, cues, from) {
        const hiss = noise(ctx), base = ctx.currentTime + .02;
        const envelope = (start, length, level, attack = .004) => {
            const gain = ctx.createGain(); gain.gain.value = .0001; gain.gain.setValueAtTime(.0001, start); gain.gain.linearRampToValueAtTime(level, start + attack);
            gain.gain.exponentialRampToValueAtTime(.0001, start + length); gain.connect(output); return gain;
        };
        const burst = (start, length, level, type, frequency, end = frequency, q = .8, attack) => {
            const source = ctx.createBufferSource(), filter = ctx.createBiquadFilter();
            source.buffer = hiss; filter.type = type; filter.Q.value = q;
            filter.frequency.setValueAtTime(frequency, start); filter.frequency.exponentialRampToValueAtTime(end, start + length);
            source.connect(filter).connect(envelope(start, length, level, attack)); source.start(start, Math.random()); source.stop(start + length);
        };
        const tone = (start, length, level, wave, frequency, end = frequency, attack) => {
            const source = ctx.createOscillator(); source.type = wave;
            source.frequency.setValueAtTime(frequency, start); source.frequency.exponentialRampToValueAtTime(end, start + length);
            source.connect(envelope(start, length, level, attack)); source.start(start); source.stop(start + length);
        };
        // A struck bell: the note with two quieter, shorter overtones.
        const bell = (start, frequency, level, length) => {
            for (const [times, share, fade] of [[1, 1, 1], [2.01, .32, .6], [3.98, .12, .3]]) tone(start, length * fade, level * share, "sine", frequency * times, undefined, .003);
        };
        const click = (start, level) => { burst(start, .018, level, "highpass", 2400); tone(start, .07, level * .9, "sine", 190, 80); };
        // Plastic sliding along the reader: quiet, fastest in the middle.
        const rub = (start, length, from, to) => {
            burst(start, length, .24, "bandpass", from, to, 1.1, length * .55);
            burst(start, length, .07, "highpass", 3800, 5200, .7, length * .6);
        };
        const play = {
            swish(t) { burst(t, .5, .32, "bandpass", 420, 1500, .8, .2); },
            card(t, length) { rub(t + .12, length - .12, 900, 2100); click(t + length - .05, .42); click(t + length + .02, .24); },
            eject(t, length) { click(t, .3); rub(t + .03, length - .03, 2100, 850); },
            reading(t) { tone(t, .07, .15, "sine", 1245); tone(t + .13, .07, .15, "sine", 1245); },
            approved(t) { bell(t, 1046.5, .2, .5); bell(t + .11, 1318.5, .2, .6); bell(t + .22, 1568, .26, 1.25); burst(t + .22, .35, .025, "highpass", 6500); },
            declined(t) { tone(t, .22, .2, "triangle", 330, 311, .01); tone(t + .24, .42, .22, "triangle", 247, 220, .01); },
            // The torn receipt flaps as it flies away, each flap quicker and fainter than the last.
            flutter(t) { for (let i = 0, at = 0; i < 6; at += .095 - i * .008, i++) { burst(t + at, .085, .75 * .8 ** i, "bandpass", 750 + i * 130, 1500 + i * 220, .8, .025); burst(t + at + .02, .03, .3 * .8 ** i, "highpass", 3600); } },
            feed(t, length) {
                // The paper motor, with one small tick for each printed line.
                for (const [wave, frequency, level] of [["sawtooth", 196, .05], ["square", 294, .018]]) {
                    const motor = ctx.createOscillator(), soft = ctx.createBiquadFilter(), gain = ctx.createGain();
                    motor.type = wave; motor.frequency.setValueAtTime(frequency * .8, t); motor.frequency.linearRampToValueAtTime(frequency, t + .07);
                    soft.type = "lowpass"; soft.frequency.value = 1500;
                    gain.gain.setValueAtTime(.0001, t); gain.gain.linearRampToValueAtTime(level, t + .04); gain.gain.setValueAtTime(level, t + length - .06); gain.gain.linearRampToValueAtTime(.0001, t + length);
                    motor.connect(soft).connect(gain).connect(output); motor.start(t); motor.stop(t + length);
                }
                for (let at = .02; at < length - .04; at += .062) burst(t + at, .04, .2, "bandpass", 2700, 2000, 1.5);
            },
            line(t) { burst(t, .055, .32, "bandpass", 2600, 1900, 1.6); tone(t, .05, .05, "square", 170, 150); },
            tear(t) { burst(t, .3, .45, "highpass", 1300, 4200, .7, .05); for (let i = 0; i < 9; i++) burst(t + i * .028, .02, .3, "bandpass", 3200 + i * 220); },
            lay(t) { burst(t, .16, .4, "lowpass", 900, 300, .7, .03); },
            stamp(t) { tone(t, .24, .85, "sine", 150, 44); burst(t, .05, .5, "lowpass", 1500, 400); burst(t + .17, .05, .1, "bandpass", 1500); },
            strain(t) { tone(t, .26, .24, "sawtooth", 95, 62, .05); burst(t, .24, .12, "bandpass", 700, 420, 2, .05); },
            beep(t) { tone(t, .13, .12, "sine", 880); },
            slide(t) { burst(t, .5, .1, "lowpass", 260, 480, .7, .2); tone(t + .5, .1, .25, "sine", 95, 55); },
            settle(t) { for (let i = 0; i < 10; i++) burst(t + i * .07 + Math.random() * .04, .05, .2, "bandpass", 2400 + Math.random() * 2200); },
            shred(t, length) {
                // Motor hum with a grinding edge, and crackles of cut paper on top.
                const hum = ctx.createGain(); hum.gain.setValueAtTime(.0001, t); hum.gain.linearRampToValueAtTime(1, t + .18); hum.gain.setValueAtTime(1, Math.max(t + .18, t + length - .3)); hum.gain.linearRampToValueAtTime(.0001, t + length + .1); hum.connect(output);
                for (const [wave, frequency, level] of [["sawtooth", 88, .1], ["square", 133, .035]]) {
                    const motor = ctx.createOscillator(), gain = ctx.createGain(), soft = ctx.createBiquadFilter();
                    soft.type = "lowpass"; soft.frequency.value = 760; gain.gain.value = level; motor.type = wave;
                    motor.frequency.setValueAtTime(frequency * .6, t); motor.frequency.linearRampToValueAtTime(frequency, t + .25);
                    motor.connect(soft).connect(gain).connect(hum); motor.start(t); motor.stop(t + length + .12);
                }
                const grind = ctx.createBufferSource(), band = ctx.createBiquadFilter(), gain = ctx.createGain();
                grind.buffer = hiss; grind.loop = true; band.type = "bandpass"; band.frequency.value = 1700; band.Q.value = .6; gain.gain.value = .13;
                grind.connect(band).connect(gain).connect(hum); grind.start(t); grind.stop(t + length + .12);
                for (let at = .1; at < length - .1; at += .035 + Math.random() * .05) burst(t + at, .03, .05 + Math.random() * .12, "bandpass", 2300 + Math.random() * 2600, undefined, 2);
            }
        };
        for (const cue of cues) {
            const late = Math.max(0, from - cue.at), length = (cue.length ?? 0) - late;
            if (late > 0 && length <= 300) continue;
            play[cue.type](base + Math.max(0, cue.at - from) / 1000, length / 1000);
        }
    }

    function stop() {
        run++;
        if (!master) return;
        const old = master; master = null;
        old.gain.setTargetAtTime(0, context.currentTime, .02); setTimeout(() => old.disconnect(), 200);
    }

    // "position" gives the scene time, because the browser may take a moment to allow sound.
    async function start(cues, position) {
        stop();
        const Context = window.AudioContext ?? window.webkitAudioContext;
        if (choice !== "on" || !Context) return;
        const mine = run;
        try { context ??= new Context(); await context.resume(); } catch { return; }
        if (mine !== run) return;
        master = context.createGain(); master.gain.value = 1; master.connect(context.destination);
        schedule(context, master, cues, position());
    }

    // For a scene whose steps wait for the server: each step adds its own cues to what is still sounding.
    async function add(cues) {
        const Context = window.AudioContext ?? window.webkitAudioContext;
        if (choice === "off" || !Context) return;
        const mine = run, asked = performance.now();
        try { context ??= new Context(); await context.resume(); } catch { return; }
        if (mine !== run) return;
        if (!master) { master = context.createGain(); master.connect(context.destination); }
        schedule(context, master, cues, performance.now() - asked);
    }

    // A scene that starts by itself is silent until the browser sees a click or a key: then the rest is heard.
    for (const gesture of ["pointerdown", "keydown"]) addEventListener(gesture, () => { if (context?.state === "suspended") context.resume().catch(() => {}); }, { capture: true, passive: true });

    window.SpeakUpInvoiceSound = {
        start, stop, schedule, add,
        get enabled() { return choice === "on"; },
        set enabled(value) { choice = value ? "on" : "off"; if (!value) stop(); try { localStorage.setItem(KEY, choice); } catch { /* private mode */ } },
        /** The card terminal: heard unless turned off. */
        get allowed() { return choice !== "off"; },
        /** The browser is holding the sound back until the person clicks. */
        get blocked() { return choice !== "off" && context?.state === "suspended"; }
    };
})();
