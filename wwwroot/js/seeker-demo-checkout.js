/* Local demo only. Never submit/store card details. The named server fields contain fictional markers only. */
(() => {
    "use strict";
    function isTestCard({ holder, number, expiry, cvv }) {
        return holder.trim().length >= 3
            && number.replace(/\s/g, "") === "4242424242424242"
            && expiry.trim() === "12/30" && cvv === "123";
    }
    // Only show partial characters of the known fictional fixture; never reveal arbitrary card details.
    function previewDetails({holder, number, expiry, cvv}) {
        const fixture = "4242424242424242";
        const digits = number.replace(/\s/g, "");
        const safeDigits = fixture.startsWith(digits) ? digits : "";
        const masked = Array.from({length:16},(_,i)=>i < 12 ? (i < safeDigits.length ? "●" : "•") : (i < safeDigits.length ? fixture[i] : "•")).join("").match(/.{4}/g).join("  ");
        const safeName = holder.trimStart().toUpperCase();
        const safeExpiry = expiry.replace(/\D/g,"");
        return {
            number: masked,
            holder: safeName || "CARDHOLDER",
            expiry: safeExpiry && "1230".startsWith(safeExpiry)
                ? (safeExpiry.padEnd(4,"·").slice(0,2)+"/"+safeExpiry.padEnd(4,"·").slice(2)) : "MM/YY",
            cvv: Array.from({length:3},(_,i)=>i<cvv.length?"●":"•").join("")
        };
    }
    if (typeof module !== "undefined" && module.exports) {
        module.exports = { isTestCard, previewDetails };
        return;
    }
    // Sends the form once, then shows the server's own result page when the scene ends.
    async function acceptPayment(form, card, from) {
        const { payItem, payAmount, payReference } = form.dataset;
        const trial = form.dataset.demoKind === "trial";
        const amountText = window.speakUpLocale?.translate(payAmount) ?? payAmount;
        const body = new URLSearchParams(new FormData(form));
        let result = null, url = "";
        const scene = await window.SpeakUpPayment.play({
            card, from,
            details: { item: payItem, amount: payAmount, reference: payReference, badge: trial ? "ACTIVE" : "PAID",
                start: trial ? "Start free trial" : `Pay ${amountText}`, paid: `${trial ? "Active" : "Paid"} · ${amountText}` },
            request: async () => {
                const response = await fetch(form.action, { method: "POST", body, credentials: "same-origin" });
                if (!response.ok) return false;
                const page = new DOMParser().parseFromString(await response.text(), "text/html");
                if (!page.querySelector("main.plans-shell")) return false;
                result = page; url = response.url;
                return Boolean(page.querySelector(".demo-receipt"));
            }
        });
        // Never resend after an unclear answer: reload and show the stored payment status.
        if (!result) { window.location.reload(); return; }
        const current = document.querySelector("main.plans-shell"), next = document.adoptNode(result.querySelector("main.plans-shell"));
        current.replaceWith(next);
        history.replaceState(null, "", url);
        bindForms();
        window.scrollTo(0, 0);
        await scene.close();
        const focus = next.querySelector(".demo-receipt h3") || next.querySelector(".plans-message");
        if (focus) { focus.tabIndex = -1; focus.focus(); }
    }
    function bindConfirm(form) {
        const button = form.querySelector("button[type=submit]");
        let busy = false;
        form.addEventListener("submit", event => {
            if (busy) { event.preventDefault(); return; }
            busy = true;
            if (!window.SpeakUpPayment?.available) return;
            event.preventDefault();
            const card = form.querySelector("template[data-pay-card]").content.querySelector("[data-card-stage]").cloneNode(true);
            const shown = previewDetails({ holder: "CARDHOLDER", number: "4242424242424242", expiry: "1230", cvv: "" });
            card.querySelector("[data-card-preview]").textContent = shown.number;
            card.querySelector("[data-name-preview]").textContent = shown.holder;
            card.querySelector("[data-expiry-preview]").textContent = shown.expiry;
            button.disabled = true;
            acceptPayment(form, card).catch(() => window.location.reload());
        });
        window.addEventListener("pageshow", event => { if (event.persisted) { busy = false; button.disabled = false; } });
    }
    function bindCardForm(form) {
        const fields = Object.fromEntries([...form.querySelectorAll("[data-demo-field]")].map(input => [input.dataset.demoField, input]));
        // With JoPACC off, the card form has only the MEPS button.
        const button = form.querySelector("button[type=submit]");
        const mepsButton = form.querySelector("[data-meps-pay]");
        const error = form.querySelector("[data-demo-error]");
        const processing = form.querySelector("[data-demo-processing]");
        const holder = form.querySelector("[data-name-preview]");
        const number = form.querySelector("[data-card-preview]");
        const expiry = form.querySelector("[data-expiry-preview]");
        const cvv = form.querySelector("[data-cvv-preview]");
        const stage = form.querySelector("[data-card-stage]");
        const motion = window.matchMedia("(prefers-reduced-motion: reduce)");
        let busy = false;
        function focusPart(part) {
            stage.dataset.active = part || "";
            stage.classList.toggle("is-flipped", part === "cvv");
        }
        function resetTilt() {
            stage.style.setProperty("--tilt-x","0deg");
            stage.style.setProperty("--tilt-y","0deg");
            stage.style.setProperty("--light-x","80%");
            stage.style.setProperty("--light-y","12%");
        }
        stage.addEventListener("pointermove", event => {
            if (busy || motion.matches || event.pointerType !== "mouse") return;
            const box=stage.getBoundingClientRect();
            const x=Math.min(1,Math.max(0,(event.clientX-box.left)/box.width));
            const y=Math.min(1,Math.max(0,(event.clientY-box.top)/box.height));
            stage.style.setProperty("--tilt-x",((0.5-y)*12)+"deg");
            stage.style.setProperty("--tilt-y",((x-0.5)*14)+"deg");
            stage.style.setProperty("--light-x",(x*100)+"%");
            stage.style.setProperty("--light-y",(y*100)+"%");
        });
        stage.addEventListener("pointerleave",resetTilt);
        Object.entries(fields).forEach(([part,input])=>{
            input.addEventListener("focus",()=>{if(!busy)focusPart(part);});
            input.addEventListener("blur",event=>{
                if(!busy && !Object.values(fields).includes(event.relatedTarget))focusPart("");
            });
        });
        function reset() {
            busy = false;
            if (button) button.disabled = false;
            if (mepsButton) mepsButton.disabled = false;
            error.hidden = true;
            processing.hidden = true;
            focusPart("");
            resetTilt();
            stage.classList.remove("is-verifying");
            stage.style.visibility = "";
            form.querySelectorAll("[data-demo-token]").forEach(input => {input.disabled = true; input.value = "";});
            Object.values(fields).forEach(input => {input.value = ""; input.disabled = false;});
            preview();
        }
        function preview() {
            const formatted=previewDetails(Object.fromEntries(Object.entries(fields).map(([key,input])=>[key,input.value])));
            // The name is sent to MEPS, so the card shows it as typed.
            holder.textContent=mepsButton && fields.holder.value.trim() ? fields.holder.value.trim().toUpperCase() : formatted.holder;
            number.textContent=formatted.number;
            expiry.textContent=formatted.expiry;
            cvv.textContent=formatted.cvv;
        }
        fields.number.addEventListener("input", () => {fields.number.value = fields.number.value.replace(/\D/g, "").slice(0,16).match(/.{1,4}/g)?.join(" ") || "";});
        fields.expiry.addEventListener("input", () => {const digits=fields.expiry.value.replace(/\D/g,"").slice(0,4);fields.expiry.value=digits.length>2?digits.slice(0,2)+"/"+digits.slice(2):digits;});
        fields.cvv.addEventListener("input", () => {fields.cvv.value=fields.cvv.value.replace(/\D/g,"").slice(0,3);});
        form.addEventListener("input", () => {error.hidden = true; preview();});
        form.addEventListener("submit", event => {
            event.preventDefault();
            if (busy) return;
            const values = Object.fromEntries(Object.entries(fields).map(([key,input])=>[key,input.value]));
            if (!isTestCard(values)) {
                error.textContent = "Card declined. Check the card number, expiry date and CVV.";
                error.hidden = false;
                Object.values(fields).forEach(input=>input.value="");
                preview();
                fields.holder.focus();
                return;
            }
            busy = true;
            button.disabled = true;
            error.hidden = true;
            processing.hidden = false;
            focusPart("");
            resetTilt();
            stage.classList.add("is-verifying");
            processing.querySelector("[data-processing-label]").textContent = form.dataset.demoKind === "trial" ? "Starting trial…" : form.dataset.demoKind === "sandbox" ? "Starting CliQ request…" : "Processing payment…";
            Object.values(fields).forEach(input=>{input.value="";input.disabled=true;});
            const markers = {card:"demo-visa",expiry:"demo-expiry",verification:"demo-code"};
            // A sandbox request is only accepted at the separate confirm step, so its scene plays there.
            if (form.dataset.demoKind !== "sandbox" && window.SpeakUpPayment?.available) {
                form.querySelectorAll("[data-demo-token]").forEach(input => {input.value=markers[input.dataset.demoToken];input.disabled=false;});
                const from = stage.getBoundingClientRect();
                stage.classList.remove("is-verifying");
                stage.style.visibility = "hidden";
                acceptPayment(form, stage.cloneNode(true), from).catch(() => window.location.reload());
                return;
            }
            window.setTimeout(() => {
                form.querySelectorAll("[data-demo-token]").forEach(input => {input.value=markers[input.dataset.demoToken];input.disabled=false;});
                // Native submit avoids the submit listener; only fixed markers, CSRF and payment ID are sent.
                HTMLFormElement.prototype.submit.call(form);
            },motion.matches ? 100 : 1250);
        });
        mepsButton?.addEventListener("click", () => {
            if (busy) return;
            const name = fields.holder.value.trim();
            if (name.length < 3) {
                error.textContent = "Enter the cardholder name first.";
                error.hidden = false;
                fields.holder.focus();
                return;
            }
            busy = true;
            mepsButton.disabled = true;
            if (button) button.disabled = true;
            form.querySelector("[data-meps-name]").value = name;
            // Card fields have no name attribute; only the holder name, payment ID and CSRF token are sent.
            Object.values(fields).forEach(input=>{input.value="";input.disabled=true;});
            form.action = mepsButton.dataset.mepsPay;
            HTMLFormElement.prototype.submit.call(form);
        });
        window.addEventListener("pageshow", reset);
        reset();
    }
    const bound = new WeakSet();
    function bindForms() {
        document.querySelectorAll("[data-demo-card-form],[data-pay-confirm]").forEach(form => {
            if (bound.has(form)) return;
            bound.add(form);
            if (form.matches("[data-pay-confirm]")) bindConfirm(form); else bindCardForm(form);
        });
    }
    bindForms();
    // The server has already verified the payment; this only plays the receipt over the final card.
    const paid = document.querySelector("[data-meps-receipt]");
    if (paid && window.SpeakUpPayment?.available) {
        const { payItem, payAmount, payReference, payPayer } = paid.dataset;
        const card = paid.querySelector("template[data-pay-card]").content.querySelector("[data-card-stage]").cloneNode(true);
        const shown = previewDetails({ holder: "CARDHOLDER", number: "4242424242424242", expiry: "1230", cvv: "" });
        card.querySelector("[data-card-preview]").textContent = shown.number;
        card.querySelector("[data-name-preview]").textContent = payPayer.toUpperCase();
        card.querySelector("[data-expiry-preview]").textContent = shown.expiry;
        const amountText = window.speakUpLocale?.translate(payAmount) ?? payAmount;
        window.SpeakUpPayment.play({
            card,
            details: { item: payItem, amount: payAmount, reference: payReference, badge: "PAID", start: `Pay ${amountText}`, paid: `Paid · ${amountText}` },
            request: async () => true
        }).then(async scene => {
            await scene.close();
            const title = document.querySelector(".demo-receipt h3");
            if (title) { title.tabIndex = -1; title.focus(); }
        });
    }
})();
