/* ==========================================================================
   EchoVault - محرك التشفير الزمني، العداد التنازلي، والمؤثرات الصوتية
   ========================================================================== */

let soundEnabled = true;
let countdownTimer = null;
let currentGeneratedUrl = "";

// 1. نظام المؤثرات الصوتية البرمجية (Web Audio API - بدون ملفات خارجية)
const AudioEngine = {
    ctx: null,
    init() {
        if (!this.ctx) {
            const AudioCtx = window.AudioContext || window.webkitAudioContext;
            if (AudioCtx) this.ctx = new AudioCtx();
        }
    },
    playTone(freq, type = "sine", duration = 0.15, vol = 0.08) {
        if (!soundEnabled) return;
        this.init();
        if (!this.ctx) return;

        const osc = this.ctx.createOscillator();
        const gain = this.ctx.createGain();
        osc.type = type;
        osc.frequency.setValueAtTime(freq, this.ctx.currentTime);

        gain.gain.setValueAtTime(vol, this.ctx.currentTime);
        gain.gain.exponentialRampToValueAtTime(0.0001, this.ctx.currentTime + duration);

        osc.connect(gain);
        gain.connect(this.ctx.destination);
        osc.start();
        osc.stop(this.ctx.currentTime + duration);
    },
    playSeal() {
        this.playTone(320, "triangle", 0.14, 0.1);
        setTimeout(() => this.playTone(520, "sine", 0.25, 0.12), 110);
        setTimeout(() => this.playTone(780, "sine", 0.35, 0.1), 220);
    },
    playTick() {
        this.playTone(880, "sine", 0.04, 0.025);
    },
    playUnlock() {
        const notes = [523.25, 659.25, 783.99, 1046.5];
        notes.forEach((n, i) => {
            setTimeout(() => this.playTone(n, "triangle", 0.35, 0.12), i * 120);
        });
    }
};

// 2. خلفية الجزيئات التفاعلية (Canvas)
function initParticleCanvas() {
    const canvas = document.getElementById("bgCanvas");
    if (!canvas) return;
    const ctx = canvas.getContext("2d");

    let width = (canvas.width = window.innerWidth);
    let height = (canvas.height = window.innerHeight);

    window.addEventListener("resize", () => {
        width = canvas.width = window.innerWidth;
        height = canvas.height = window.innerHeight;
    });

    const particles = Array.from({ length: 55 }, () => ({
        x: Math.random() * width,
        y: Math.random() * height,
        vx: (Math.random() - 0.5) * 0.45,
        vy: (Math.random() - 0.5) * 0.45,
        size: Math.random() * 2 + 0.8
    }));

    function animate() {
        ctx.clearRect(0, 0, width, height);
        for (let i = 0; i < particles.length; i++) {
            const p = particles[i];
            p.x += p.vx;
            p.y += p.vy;

            if (p.x < 0 || p.x > width) p.vx *= -1;
            if (p.y < 0 || p.y > height) p.vy *= -1;

            ctx.beginPath();
            ctx.arc(p.x, p.y, p.size, 0, Math.PI * 2);
            ctx.fillStyle = "rgba(0, 240, 255, 0.45)";
            ctx.fill();

            for (let j = i + 1; j < particles.length; j++) {
                const p2 = particles[j];
                const dist = Math.hypot(p.x - p2.x, p.y - p2.y);
                if (dist < 120) {
                    ctx.beginPath();
                    ctx.moveTo(p.x, p.y);
                    ctx.lineTo(p2.x, p2.y);
                    ctx.strokeStyle = `rgba(139, 92, 246, ${0.15 * (1 - dist / 120)})`;
                    ctx.lineWidth = 0.7;
                    ctx.stroke();
                }
            }
        }
        requestAnimationFrame(animate);
    }
    animate();
}

// 3. محرك التشفير وفك التشفير (AES-GCM عبر Web Crypto API)
const CryptoVault = {
    async deriveKey(unlockTimestamp) {
        const enc = new TextEncoder();
        const salt = enc.encode("EchoVault-TimeLock-Salt-v1");
        const keyMaterial = await window.crypto.subtle.importKey(
            "raw",
            enc.encode(`EV_LOCK_${unlockTimestamp}_SECRET`),
            { name: "PBKDF2" },
            false,
            ["deriveKey"]
        );
        return window.crypto.subtle.deriveKey(
            {
                name: "PBKDF2",
                salt: salt,
                iterations: 100000,
                hash: "SHA-256"
            },
            keyMaterial,
            { name: "AES-GCM", length: 256 },
            false,
            ["encrypt", "decrypt"]
        );
    },

    async encryptMessage(plainText, unlockTimestamp) {
        const enc = new TextEncoder();
        const iv = window.crypto.getRandomValues(new Uint8Array(12));
        const key = await this.deriveKey(unlockTimestamp);
        const cipherBuffer = await window.crypto.subtle.encrypt(
            { name: "AES-GCM", iv },
            key,
            enc.encode(plainText)
        );
        return {
            iv: this.bufToBase64(iv),
            data: this.bufToBase64(new Uint8Array(cipherBuffer))
        };
    },

    async decryptMessage(cipherBase64, ivBase64, unlockTimestamp) {
        const dec = new TextDecoder();
        const iv = this.base64ToBuf(ivBase64);
        const cipherBytes = this.base64ToBuf(cipherBase64);
        const key = await this.deriveKey(unlockTimestamp);
        const plainBuffer = await window.crypto.subtle.decrypt(
            { name: "AES-GCM", iv },
            key,
            cipherBytes
        );
        return dec.decode(plainBuffer);
    },

    bufToBase64(bytes) {
        let binary = "";
        for (let i = 0; i < bytes.byteLength; i++) {
            binary += String.fromCharCode(bytes[i]);
        }
        return btoa(binary);
    },

    base64ToBuf(base64) {
        const binary = atob(base64);
        const bytes = new Uint8Array(binary.length);
        for (let i = 0; i < binary.length; i++) {
            bytes[i] = binary.charCodeAt(i);
        }
        return bytes;
    },

    encodePayload(obj) {
        const json = JSON.stringify(obj);
        const bytes = new TextEncoder().encode(json);
        return this.bufToBase64(bytes)
            .replace(/\+/g, "-")
            .replace(/\//g, "_")
            .replace(/=+$/, "");
    },

    decodePayload(encoded) {
        let base64 = encoded.replace(/-/g, "+").replace(/_/g, "/");
        while (base64.length % 4) base64 += "=";
        const bytes = this.base64ToBuf(base64);
        const json = new TextDecoder().decode(bytes);
        return JSON.parse(json);
    }
};

// 4. إدارة الواجهات والإشعارات
function showToast(message) {
    const container = document.getElementById("toastContainer");
    const toast = document.createElement("div");
    toast.className = "toast";
    toast.textContent = message;
    container.appendChild(toast);
    setTimeout(() => {
        toast.style.opacity = "0";
        toast.style.transform = "translateY(10px)";
        setTimeout(() => toast.remove(), 250);
    }, 3200);
}

function switchSection(sectionId) {
    ["createSection", "shareSection", "viewSection"].forEach(id => {
        const el = document.getElementById(id);
        if (id === sectionId) {
            el.classList.remove("hidden-section");
            el.classList.add("active-section");
        } else {
            el.classList.add("hidden-section");
            el.classList.remove("active-section");
        }
    });
}

function resetToHome() {
    if (countdownTimer) clearInterval(countdownTimer);
    history.replaceState(null, "", window.location.pathname);
    document.getElementById("capsuleForm").reset();
    document.getElementById("charCount").textContent = "0";
    setDefaultDateTime(60);
    switchSection("createSection");
}

function openHowItWorks() {
    document.getElementById("infoModal").classList.remove("hidden");
}

function closeHowItWorks() {
    document.getElementById("infoModal").classList.add("hidden");
}

// 5. ضبط التاريخ والوقت الافتراضي
function setDefaultDateTime(minutesToAdd) {
    const input = document.getElementById("unlockDateTime");
    if (!input) return;
    const target = new Date(Date.now() + minutesToAdd * 60000);
    const offset = target.getTimezoneOffset() * 60000;
    const localISO = new Date(target.getTime() - offset).toISOString().slice(0, 16);
    input.value = localISO;
}

// 6. إنشاء الكبسولة وتوليد الرابط
async function handleCreateCapsule(e) {
    e.preventDefault();
    const sender = document.getElementById("senderName").value.trim() || "مجهول";
    const title = document.getElementById("capsuleTitle").value.trim();
    const message = document.getElementById("secretMessage").value;
    const dateVal = document.getElementById("unlockDateTime").value;
    const selfDestruct = document.getElementById("selfDestruct").checked;

    const unlockTime = new Date(dateVal).getTime();
    const createdAt = Date.now();

    if (!unlockTime || unlockTime <= createdAt + 5000) {
        showToast("⚠️ يرجى اختيار وقت في المستقبل!");
        return;
    }

    const sealBtn = document.getElementById("sealBtn");
    sealBtn.disabled = true;

    try {
        const encrypted = await CryptoVault.encryptMessage(message, unlockTime);
        const payload = {
            v: 1,
            s: sender,
            t: title,
            c: createdAt,
            u: unlockTime,
            d: selfDestruct ? 1 : 0,
            iv: encrypted.iv,
            m: encrypted.data
        };

        const encoded = CryptoVault.encodePayload(payload);
        const baseUrl = window.location.href.split("#")[0];
        currentGeneratedUrl = `${baseUrl}#capsule=${encoded}`;

        document.getElementById("generatedLink").value = currentGeneratedUrl;
        document.getElementById("displayUnlockDate").textContent = new Date(unlockTime).toLocaleString("ar-EG", {
            dateStyle: "full",
            timeStyle: "short"
        });

        AudioEngine.playSeal();
        switchSection("shareSection");
        showToast("🔒 تم تشفير الكبسولة وإغلاقها بنجاح!");
    } catch (err) {
        console.error(err);
        showToast("❌ حدث خطأ أثناء التشفير.");
    } finally {
        sealBtn.disabled = false;
    }
}

// 7. قراءة الرابط وعرض العداد التنازلي أو كشف الرسالة
function checkUrlForCapsule() {
    const hash = window.location.hash;
    if (!hash || !hash.startsWith("#capsule=")) return false;

    try {
        const encoded = hash.replace("#capsule=", "");
        const payload = CryptoVault.decodePayload(encoded);
        loadCapsuleView(payload);
        return true;
    } catch (err) {
        console.error("Invalid capsule data:", err);
        showToast("⚠️ رابط الكبسولة غير صالح أو تالف.");
        return false;
    }
}

function loadCapsuleView(payload) {
    if (countdownTimer) clearInterval(countdownTimer);

    switchSection("viewSection");
    document.getElementById("viewSender").textContent = `من: ${payload.s}`;
    document.getElementById("viewTitle").textContent = payload.t;

    const lockedState = document.getElementById("lockedState");
    const unlockedState = document.getElementById("unlockedState");
    const statusPill = document.getElementById("capsuleStatusPill");

    async function unlockNow() {
        clearInterval(countdownTimer);
        lockedState.classList.add("hidden");
        unlockedState.classList.remove("hidden");
        statusPill.textContent = "🔓 كبسولة مفتوحة";
        statusPill.classList.add("unlocked");

        try {
            const plainText = await CryptoVault.decryptMessage(payload.m, payload.iv, payload.u);
            document.getElementById("revealedMessage").textContent = plainText;
            AudioEngine.playUnlock();

            if (payload.d === 1) {
                document.getElementById("destructWarning").classList.remove("hidden");
                history.replaceState(null, "", window.location.pathname);
            }
        } catch (e) {
            document.getElementById("revealedMessage").textContent = "تعذر فك التشفير: البيانات تالفة.";
        }
    }

    function updateCountdown() {
        const now = Date.now();
        const remaining = payload.u - now;

        if (remaining <= 0) {
            unlockNow();
            return;
        }

        lockedState.classList.remove("hidden");
        unlockedState.classList.add("hidden");
        statusPill.textContent = "🔒 كبسولة مغلقة زمنياً";
        statusPill.classList.remove("unlocked");

        const days = Math.floor(remaining / (1000 * 60 * 60 * 24));
        const hours = Math.floor((remaining / (1000 * 60 * 60)) % 24);
        const minutes = Math.floor((remaining / (1000 * 60)) % 60);
        const seconds = Math.floor((remaining / 1000) % 60);

        document.getElementById("cdDays").textContent = String(days).padStart(2, "0");
        document.getElementById("cdHours").textContent = String(hours).padStart(2, "0");
        document.getElementById("cdMinutes").textContent = String(minutes).padStart(2, "0");
        document.getElementById("cdSeconds").textContent = String(seconds).padStart(2, "0");

        const totalDuration = Math.max(1, payload.u - payload.c);
        const elapsed = Math.max(0, now - payload.c);
        const progress = Math.min(100, (elapsed / totalDuration) * 100);
        document.getElementById("timeProgressBar").style.width = `${progress}%`;

        if (remaining <= 10000) {
            AudioEngine.playTick();
        }
    }

    updateCountdown();
    countdownTimer = setInterval(updateCountdown, 1000);
}

// 8. أزرار المشاركة والنسخ
function copyToClipboard(text, successMsg) {
    navigator.clipboard.writeText(text).then(() => {
        showToast(successMsg);
    }).catch(() => {
        showToast("⚠️ تعذر النسخ التلقائي، انسخ النص يدوياً.");
    });
}

function shareToWhatsApp() {
    const title = document.getElementById("capsuleTitle").value.trim();
    const text = `⏳ أرسلت لك كبسولة زمنية مشفرة بعنوان: "${title}"\nافتح الرابط لمعرفة متى ستُكشف الرسالة:\n${currentGeneratedUrl}`;
    window.open(`https://wa.me/?text=${encodeURIComponent(text)}`, "_blank");
}

function shareToTwitter() {
    const title = document.getElementById("capsuleTitle").value.trim();
    const text = `⏳ أغلقت كبسولة زمنية مشفرة بعنوان: "${title}" على EchoVault! لن يتمكن أحد من فتحها قبل الموعد المحدد:`;
    window.open(`https://twitter.com/intent/tweet?text=${encodeURIComponent(text)}&url=${encodeURIComponent(currentGeneratedUrl)}`, "_blank");
}

function previewCreatedCapsule() {
    if (!currentGeneratedUrl) return;
    window.location.hash = currentGeneratedUrl.split("#")[1];
    checkUrlForCapsule();
}

function copyRevealedText() {
    const text = document.getElementById("revealedMessage").textContent;
    copyToClipboard(text, "✅ تم نسخ نص الرسالة!");
}

// 9. تهيئة التطبيق عند التحميل
document.addEventListener("DOMContentLoaded", () => {
    initParticleCanvas();
    setDefaultDateTime(60);

    const msgInput = document.getElementById("secretMessage");
    const charCount = document.getElementById("charCount");
    msgInput.addEventListener("input", () => {
        charCount.textContent = msgInput.value.length;
    });

    document.querySelectorAll(".preset-btn").forEach(btn => {
        btn.addEventListener("click", () => {
            document.querySelectorAll(".preset-btn").forEach(b => b.classList.remove("active"));
            btn.classList.add("active");
            const mins = parseInt(btn.dataset.minutes, 10);
            setDefaultDateTime(mins);
            AudioEngine.playTone(600, "sine", 0.06, 0.05);
        });
    });

    document.getElementById("capsuleForm").addEventListener("submit", handleCreateCapsule);

    document.getElementById("copyLinkBtn").addEventListener("click", () => {
        copyToClipboard(currentGeneratedUrl, "📋 تم نسخ رابط الكبسولة المشفر!");
    });

    const soundBtn = document.getElementById("soundToggle");
    soundBtn.addEventListener("click", () => {
        soundEnabled = !soundEnabled;
        soundBtn.textContent = soundEnabled ? "🔊" : "🔇";
        showToast(soundEnabled ? "🔊 تم تفعيل المؤثرات الصوتية" : "🔇 تم كتم الصوت");
    });

    window.addEventListener("hashchange", checkUrlForCapsule);

    checkUrlForCapsule();
});