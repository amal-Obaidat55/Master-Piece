/* Local demo only. Never submit/store card details. The named server fields contain fictional markers only. */
(() => {
    "use strict";
    function isTestCard({ holder, number, expiry, cvv }) {
        return holder.trim().toUpperCase() === "DEMO USER"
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
            holder: safeName && "DEMO USER".startsWith(safeName) ? safeName : "CARDHOLDER",
            expiry: safeExpiry && "1230".startsWith(safeExpiry)
                ? (safeExpiry.padEnd(4,"·").slice(0,2)+"/"+safeExpiry.padEnd(4,"·").slice(2)) : "MM/YY",
            cvv: Array.from({length:3},(_,i)=>i<cvv.length?"●":"•").join("")
        };
    }
    if (typeof module !== "undefined" && module.exports) {
        module.exports = { isTestCard, previewDetails };
        return;
    }
    document.querySelectorAll("[data-demo-card-form]").forEach(form => {
        const fields = Object.fromEntries([...form.querySelectorAll("[data-demo-field]")].map(input => [input.dataset.demoField, input]));
        const button = form.querySelector("button[type=submit]");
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
            button.disabled = false;
            error.hidden = true;
            processing.hidden = true;
            focusPart("");
            resetTilt();
            stage.classList.remove("is-verifying");
            form.querySelectorAll("[data-demo-token]").forEach(input => {input.disabled = true; input.value = "";});
            Object.values(fields).forEach(input => {input.value = ""; input.disabled = false;});
            preview();
        }
        function preview() {
            const formatted=previewDetails(Object.fromEntries(Object.entries(fields).map(([key,input])=>[key,input.value])));
            holder.textContent=formatted.holder;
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
                error.textContent = "Test card declined. Use only the fictional details under ‘View test card details’.";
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
            processing.querySelector("[data-processing-label]").textContent = form.dataset.demoKind === "trial" ? "Starting local trial…" : form.dataset.demoKind === "sandbox" ? "Starting CliQ sandbox request…" : "Processing test payment…";
            Object.values(fields).forEach(input=>{input.value="";input.disabled=true;});
            const markers = {card:"demo-visa",expiry:"demo-expiry",verification:"demo-code"};
            window.setTimeout(() => {
                form.querySelectorAll("[data-demo-token]").forEach(input => {input.value=markers[input.dataset.demoToken];input.disabled=false;});
                // Native submit avoids the submit listener; only fixed markers, CSRF and payment ID are sent.
                HTMLFormElement.prototype.submit.call(form);
            },motion.matches ? 100 : 1250);
        });
        window.addEventListener("pageshow", reset);
        reset();
    });
})();
