// --- State & Settings ---
const state = {
    ws: null,
    connected: false,
    authenticated: false,
    screenRes: { width: 1920, height: 1080 },
    sensitivity: 2.5,
    haptic: true,
    fps: 0,
    framesThisSec: 0,
    lastFpsTime: Date.now(),
    zoom: 1.0,
    panX: 0,
    panY: 0,
    streamActive: true,
    quality: 85,
    scale: 100,
    targetFps: 25,
    qualityMode: 1 // 0: 4G Saver, 1: Crystal HD (85%), 2: Ultra 100% (95%)
};

// --- DOM Elements ---
const canvas = document.getElementById('screen-canvas');
const ctx = canvas.getContext('2d', { alpha: false, desynchronized: true });
ctx.imageSmoothingEnabled = true;
ctx.imageSmoothingQuality = 'high';

const canvasWrapper = document.getElementById('screen-canvas-wrapper');
const screenViewport = document.getElementById('screen-viewport');
const streamLoader = document.getElementById('stream-loader');
const fpsCounter = document.getElementById('fps-counter');
const statusBadge = document.getElementById('connection-status');
const longpressRing = document.getElementById('longpress-indicator');
const touchLaser = document.getElementById('touch-laser');
const screenResInfo = document.getElementById('screen-res-info');

const nativeKbInput = document.getElementById('native-kb-input');
const headerKbBtn = document.getElementById('header-kb-btn');
const btnScreenKb = document.getElementById('btn-screen-kb');
const btnOpenNativeKeyboard = document.getElementById('btn-open-native-keyboard');
const quickActionsToggle = document.getElementById('quick-actions-toggle');
const quickActionsDrawer = document.getElementById('quick-actions-drawer');
const fullscreenBtn = document.getElementById('fullscreen-btn');
const btnZoomReset = document.getElementById('btn-zoom-reset');
const btnQuickQuality = document.getElementById('btn-quick-quality');

const btnScreenLeftClick = document.getElementById('btn-screen-left-click');
const btnScreenRightClick = document.getElementById('btn-screen-right-click');
const btnScreenDoubleClick = document.getElementById('btn-screen-double-click');

const touchpad = document.getElementById('touchpad');
const touchRipple = document.getElementById('touch-ripple');
const scrollSlider = document.getElementById('scroll-slider');
const btnLeftClick = document.getElementById('btn-left-click');
const btnRightClick = document.getElementById('btn-right-click');
const btnMiddleClick = document.getElementById('btn-middle-click');

const textInput = document.getElementById('text-input');
const btnSendText = document.getElementById('btn-send-text');

const pinModal = document.getElementById('pin-modal');
const pinInput = document.getElementById('pin-input');
const btnSubmitPin = document.getElementById('btn-submit-pin');
const pinError = document.getElementById('pin-error');

function vibrate(ms = 15) {
    if (state.haptic && 'vibrate' in navigator) {
        try {
            navigator.vibrate(ms);
        } catch (e) {}
    }
}

function updateStatus(cls, text) {
    if (statusBadge) {
        statusBadge.className = `status-badge ${cls}`;
        statusBadge.textContent = text;
    }
}

// --- WebSocket & Messaging Engine ---
function sendMsg(payload) {
    if (state.ws && state.ws.readyState === WebSocket.OPEN) {
        state.ws.send(JSON.stringify(payload));
    }
}

function getQueryPin() {
    const params = new URLSearchParams(window.location.search);
    return params.get('pin') || sessionStorage.getItem('remote_pin') || '';
}

function initWebSocket() {
    const protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:';
    const pin = getQueryPin();
    const wsUrl = `${protocol}//${window.location.host}?pin=${encodeURIComponent(pin)}`;

    try {
        state.ws = new WebSocket(wsUrl);
        state.ws.binaryType = 'blob';

        state.ws.onopen = () => {
            state.connected = true;
            updateStatus('connected', '🟢 Connected');
            // Ensure server starts with high quality
            sendMsg({ type: 'config', quality: state.quality, scale: state.scale, fps: state.targetFps });
        };

        let pendingFrameBlob = null;
        let isFrameRendering = false;

        async function processLiveFrameQueue() {
            if (isFrameRendering || !pendingFrameBlob) return;
            isFrameRendering = true;
            const blob = pendingFrameBlob;
            pendingFrameBlob = null; // Always grab newest frame

            try {
                const imageBitmap = await createImageBitmap(blob);

                if (canvas.width !== imageBitmap.width || canvas.height !== imageBitmap.height) {
                    canvas.width = imageBitmap.width;
                    canvas.height = imageBitmap.height;
                    ctx.imageSmoothingEnabled = true;
                    ctx.imageSmoothingQuality = 'high';
                }

                ctx.drawImage(imageBitmap, 0, 0);
                imageBitmap.close();

                if (streamLoader && !streamLoader.classList.contains('hidden')) {
                    streamLoader.classList.add('hidden');
                }

                // FPS Calculation
                state.framesThisSec++;
                const now = Date.now();
                if (now - state.lastFpsTime >= 1000) {
                    state.fps = state.framesThisSec;
                    state.framesThisSec = 0;
                    state.lastFpsTime = now;
                    if (fpsCounter) {
                        fpsCounter.textContent = `${state.fps} FPS`;
                    }
                }
            } catch (e) {} finally {
                isFrameRendering = false;
                if (pendingFrameBlob) {
                    requestAnimationFrame(processLiveFrameQueue);
                }
            }
        }

        state.ws.onmessage = async (event) => {
            // 1. Binary Screen Frame from Laptop (Ultra-fast dispatch)
            if (event.data instanceof Blob) {
                pendingFrameBlob = event.data;
                processLiveFrameQueue();
                return;
            }

            // 2. JSON Control Messages
            try {
                const msg = JSON.parse(event.data);

                if (msg.type === 'init') {
                    if (msg.screen) {
                        state.screenRes = msg.screen;
                        if (screenResInfo) screenResInfo.textContent = `${msg.screen.width} × ${msg.screen.height}`;
                    }
                    if (msg.pinRequired) {
                        showPinModal();
                    } else {
                        state.authenticated = true;
                        hidePinModal();
                    }
                } else if (msg.type === 'auth_success') {
                    state.authenticated = true;
                    hidePinModal();
                    if (msg.screen) state.screenRes = msg.screen;
                } else if (msg.type === 'auth_failed') {
                    showPinModal('Invalid PIN! Please check laptop terminal.');
                } else if (msg.type === 'auth_required') {
                    showPinModal();
                }
            } catch (e) {}
        };

        state.ws.onclose = () => {
            state.connected = false;
            updateStatus('disconnected', '🔴 Reconnecting...');
            setTimeout(initWebSocket, 2000);
        };

        state.ws.onerror = () => {
            state.connected = false;
        };
    } catch (e) {
        setTimeout(initWebSocket, 2000);
    }
}

// --- Live Screen Frame Renderer (High Speed & Crystal Clear) ---
async function renderScreenFrame(blob) {
    try {
        const imageBitmap = await createImageBitmap(blob);

        if (canvas.width !== imageBitmap.width || canvas.height !== imageBitmap.height) {
            canvas.width = imageBitmap.width;
            canvas.height = imageBitmap.height;
            ctx.imageSmoothingEnabled = true;
            ctx.imageSmoothingQuality = 'high';
        }

        ctx.drawImage(imageBitmap, 0, 0);
        imageBitmap.close();

        if (streamLoader && !streamLoader.classList.contains('hidden')) {
            streamLoader.classList.add('hidden');
        }

        // FPS Calculation
        state.framesThisSec++;
        const now = Date.now();
        if (now - state.lastFpsTime >= 1000) {
            state.fps = state.framesThisSec;
            state.framesThisSec = 0;
            state.lastFpsTime = now;
            if (fpsCounter) {
                fpsCounter.textContent = `${state.fps} FPS`;
            }
        }
    } catch (e) {}
}

// --- Zoom & Pan Management on Live Screen ---
function applyZoomPan() {
    state.zoom = Math.max(1.0, Math.min(4.0, state.zoom));
    if (state.zoom === 1.0) {
        state.panX = 0;
        state.panY = 0;
    }
    canvasWrapper.style.transform = `translate(${state.panX}px, ${state.panY}px) scale(${state.zoom})`;
    btnZoomReset.textContent = `🔍 ${state.zoom.toFixed(1)}x`;
}

btnZoomReset.addEventListener('click', () => {
    state.zoom = 1.0;
    state.panX = 0;
    state.panY = 0;
    applyZoomPan();
    vibrate(15);
});

// --- Quick Quality Switcher Pill ---
const qualityModes = [
    { name: '⚡ 4G Fast', quality: 60, scale: 75, fps: 20 },
    { name: '✨ Crystal HD', quality: 85, scale: 100, fps: 25 },
    { name: '💎 100% Ultra', quality: 95, scale: 100, fps: 30 }
];

if (btnQuickQuality) {
    btnQuickQuality.addEventListener('click', () => {
        state.qualityMode = (state.qualityMode + 1) % qualityModes.length;
        const current = qualityModes[state.qualityMode];

        state.quality = current.quality;
        state.scale = current.scale;
        state.targetFps = current.fps;

        btnQuickQuality.textContent = current.name;
        document.getElementById('quality-slider').value = current.quality;
        document.getElementById('quality-label').textContent = `${current.quality}%`;
        document.getElementById('quality-mode-label').textContent = current.name;

        sendMsg({ type: 'config', quality: current.quality, scale: current.scale, fps: current.fps });
        vibrate(20);
    });
}

// --- Screen Normalized Coordinates Calculator ---
function getNormalizedScreenCoords(clientX, clientY) {
    const rect = canvas.getBoundingClientRect();
    const x = (clientX - rect.left) / rect.width;
    const y = (clientY - rect.top) / rect.height;

    return {
        x: Math.max(0, Math.min(1, x)),
        y: Math.max(0, Math.min(1, y)),
        inBounds: clientX >= rect.left && clientX <= rect.right && clientY >= rect.top && clientY <= rect.bottom
    };
}

// --- Live Screen Touch & Gesture Engine ---
let screenTouch = {
    startX: 0,
    startY: 0,
    lastX: 0,
    lastY: 0,
    startTime: 0,
    tapCount: 0,
    lastTapTime: 0,
    isDragging: false,
    longPressTimer: null,
    isPinching: false,
    initialPinchDist: 0,
    initialZoom: 1.0,
    initialPanX: 0,
    initialPanY: 0,
    panStartX: 0,
    panStartY: 0
};

screenViewport.addEventListener('touchstart', (e) => {
    if (e.touches.length === 1) {
        const t = e.touches[0];
        screenTouch.startX = t.clientX;
        screenTouch.startY = t.clientY;
        screenTouch.lastX = t.clientX;
        screenTouch.lastY = t.clientY;
        screenTouch.startTime = Date.now();
        screenTouch.isDragging = false;
        screenTouch.isPinching = false;

        const coords = getNormalizedScreenCoords(t.clientX, t.clientY);

        // Show Laser Touch dot
        touchLaser.style.left = `${t.clientX}px`;
        touchLaser.style.top = `${t.clientY}px`;
        touchLaser.style.display = 'block';

        // Long-press detection for Right Click
        longpressRing.style.left = `${t.clientX}px`;
        longpressRing.style.top = `${t.clientY}px`;
        longpressRing.classList.remove('active');

        screenTouch.longPressTimer = setTimeout(() => {
            longpressRing.classList.add('active');
            vibrate(40);
            sendMsg({ type: 'abs_click', x: coords.x, y: coords.y, button: 'right' });
            setTimeout(() => longpressRing.classList.remove('active'), 300);
        }, 420);

    } else if (e.touches.length === 2) {
        // Two-Finger Pinch-to-Zoom & Pan
        clearTimeout(screenTouch.longPressTimer);
        longpressRing.classList.remove('active');
        touchLaser.style.display = 'none';

        screenTouch.isPinching = true;
        const dx = e.touches[0].clientX - e.touches[1].clientX;
        const dy = e.touches[0].clientY - e.touches[1].clientY;
        screenTouch.initialPinchDist = Math.hypot(dx, dy);
        screenTouch.initialZoom = state.zoom;
        screenTouch.panStartX = (e.touches[0].clientX + e.touches[1].clientX) / 2;
        screenTouch.panStartY = (e.touches[0].clientY + e.touches[1].clientY) / 2;
        screenTouch.initialPanX = state.panX;
        screenTouch.initialPanY = state.panY;
    }
}, { passive: false });

screenViewport.addEventListener('touchmove', (e) => {
    e.preventDefault();

    if (e.touches.length === 1 && !screenTouch.isPinching) {
        const t = e.touches[0];
        const dist = Math.hypot(t.clientX - screenTouch.startX, t.clientY - screenTouch.startY);

        if (dist > 12 && screenTouch.longPressTimer) {
            clearTimeout(screenTouch.longPressTimer);
            screenTouch.longPressTimer = null;
            longpressRing.classList.remove('active');
        }

        touchLaser.style.left = `${t.clientX}px`;
        touchLaser.style.top = `${t.clientY}px`;

        const coords = getNormalizedScreenCoords(t.clientX, t.clientY);

        // If moved after holding or fast drag, trigger absolute drag
        if (dist > 16) {
            if (!screenTouch.isDragging) {
                screenTouch.isDragging = true;
                sendMsg({ type: 'abs_down', x: coords.x, y: coords.y, button: 'left' });
            } else {
                sendMsg({ type: 'abs_move', x: coords.x, y: coords.y });
            }
        }

        screenTouch.lastX = t.clientX;
        screenTouch.lastY = t.clientY;

    } else if (e.touches.length === 2 && screenTouch.isPinching) {
        // Pinch Zoom calculation
        const dx = e.touches[0].clientX - e.touches[1].clientX;
        const dy = e.touches[0].clientY - e.touches[1].clientY;
        const currentDist = Math.hypot(dx, dy);

        if (screenTouch.initialPinchDist > 0) {
            const zoomDelta = currentDist / screenTouch.initialPinchDist;
            state.zoom = screenTouch.initialZoom * zoomDelta;

            const currentPanX = (e.touches[0].clientX + e.touches[1].clientX) / 2;
            const currentPanY = (e.touches[0].clientY + e.touches[1].clientY) / 2;
            state.panX = screenTouch.initialPanX + (currentPanX - screenTouch.panStartX);
            state.panY = screenTouch.initialPanY + (currentPanY - screenTouch.panStartY);

            applyZoomPan();
        }
    }
}, { passive: false });

screenViewport.addEventListener('touchend', (e) => {
    clearTimeout(screenTouch.longPressTimer);
    longpressRing.classList.remove('active');
    touchLaser.style.display = 'none';

    if (screenTouch.isDragging) {
        screenTouch.isDragging = false;
        const coords = getNormalizedScreenCoords(screenTouch.lastX, screenTouch.lastY);
        sendMsg({ type: 'abs_up', x: coords.x, y: coords.y, button: 'left' });
        vibrate(20);
        return;
    }

    if (e.touches.length === 0 && !screenTouch.isPinching) {
        const duration = Date.now() - screenTouch.startTime;
        const dist = Math.hypot(screenTouch.lastX - screenTouch.startX, screenTouch.lastY - screenTouch.startY);

        if (duration < 280 && dist < 15) {
            const coords = getNormalizedScreenCoords(screenTouch.lastX, screenTouch.lastY);
            const now = Date.now();

            if (now - screenTouch.lastTapTime < 320) {
                // Double Click
                sendMsg({ type: 'abs_click', x: coords.x, y: coords.y, button: 'double' });
                vibrate(30);
                screenTouch.lastTapTime = 0;
            } else {
                // Single Click
                screenTouch.lastTapTime = now;
                sendMsg({ type: 'abs_click', x: coords.x, y: coords.y, button: 'left' });
                vibrate(15);
            }
        }
    }

    if (e.touches.length === 0) {
        screenTouch.isPinching = false;
    }
}, { passive: false });

// --- Screen Floating Buttons ---
btnScreenLeftClick.addEventListener('click', () => {
    sendMsg({ type: 'click', button: 'left' });
    vibrate(15);
});

btnScreenRightClick.addEventListener('click', () => {
    sendMsg({ type: 'click', button: 'right' });
    vibrate(25);
});

btnScreenDoubleClick.addEventListener('click', () => {
    sendMsg({ type: 'click', button: 'double' });
    vibrate(30);
});

btnScreenKb.addEventListener('click', () => {
    triggerNativeKeyboard();
});

// --- Tab Navigation ---
document.querySelectorAll('.nav-tab').forEach(tab => {
    tab.addEventListener('click', () => {
        document.querySelectorAll('.nav-tab').forEach(t => t.classList.remove('active'));
        document.querySelectorAll('.panel').forEach(p => p.classList.remove('active'));

        tab.classList.add('active');
        const targetPanelId = tab.getAttribute('data-tab');
        document.getElementById(targetPanelId).classList.add('active');
        vibrate(10);
    });
});

// --- Quick Windows Keys Drawer Toggle ---
quickActionsToggle.addEventListener('click', () => {
    quickActionsDrawer.classList.toggle('hidden');
    vibrate(15);
});

// Quick Action Chips
document.querySelectorAll('.quick-chip').forEach(btn => {
    btn.addEventListener('click', () => {
        const key = btn.getAttribute('data-key');
        const combo = btn.getAttribute('data-combo');

        if (key) {
            sendMsg({ type: 'key', key: key });
        } else if (combo) {
            const parts = combo.split(' ');
            if (parts.length === 2) {
                sendMsg({ type: 'combo', mod: parts[0], key: parts[1] });
            } else if (parts.length === 3) {
                sendMsg({ type: 'combo', mod: parts[0], mod2: parts[1], key: parts[2] });
            }
        }
        vibrate(20);
    });
});

// --- Mobile Native Keyboard Trigger & Engine ---
function triggerNativeKeyboard() {
    nativeKbInput.value = ' ';
    nativeKbInput.focus();
    nativeKbInput.setSelectionRange(1, 1);
    vibrate(25);
}

if (headerKbBtn) headerKbBtn.addEventListener('click', triggerNativeKeyboard);
if (btnOpenNativeKeyboard) btnOpenNativeKeyboard.addEventListener('click', triggerNativeKeyboard);

nativeKbInput.addEventListener('input', (e) => {
    const currentVal = nativeKbInput.value;
    if (currentVal.length > 1) {
        const typedChar = currentVal.substring(1);
        sendMsg({ type: 'text', text: typedChar });
    } else if (currentVal.length === 0) {
        sendMsg({ type: 'key', key: 'BACKSPACE' });
    }

    nativeKbInput.value = ' ';
    nativeKbInput.setSelectionRange(1, 1);
});

nativeKbInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
        sendMsg({ type: 'key', key: 'ENTER' });
        vibrate(20);
    }
});

// Text Input Field & Send Button
btnSendText.addEventListener('click', () => {
    const text = textInput.value;
    if (text) {
        sendMsg({ type: 'text', text: text });
        textInput.value = '';
        vibrate(15);
    }
});

textInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
        e.preventDefault();
        const text = textInput.value;
        if (text) {
            sendMsg({ type: 'text', text: text });
            textInput.value = '';
        }
        sendMsg({ type: 'key', key: 'ENTER' });
        vibrate(15);
    }
});

// --- Touchpad Panel (Smooth Trackpad Mode) ---
let padState = {
    startX: 0,
    startY: 0,
    lastX: 0,
    lastY: 0,
    startTime: 0,
    isDragging: false,
    dragTimer: null,
    isTwoFinger: false,
    lastTwoFingerY: 0,
    accX: 0,
    accY: 0
};

touchpad.addEventListener('touchstart', (e) => {
    padState.startTime = Date.now();
    padState.accX = 0;
    padState.accY = 0;

    if (e.touches.length === 1) {
        const t = e.touches[0];
        padState.startX = t.clientX;
        padState.startY = t.clientY;
        padState.lastX = t.clientX;
        padState.lastY = t.clientY;
        padState.isDragging = false;
        padState.isTwoFinger = false;

        const rect = touchpad.getBoundingClientRect();
        touchRipple.style.left = `${t.clientX - rect.left}px`;
        touchRipple.style.top = `${t.clientY - rect.top}px`;
        touchRipple.style.display = 'block';

        padState.dragTimer = setTimeout(() => {
            padState.isDragging = true;
            sendMsg({ type: 'mousedown', button: 'left' });
            vibrate(40);
        }, 320);

    } else if (e.touches.length === 2) {
        clearTimeout(padState.dragTimer);
        padState.isTwoFinger = true;
        padState.lastTwoFingerY = (e.touches[0].clientY + e.touches[1].clientY) / 2;
        touchRipple.style.display = 'none';
    }
}, { passive: false });

touchpad.addEventListener('touchmove', (e) => {
    e.preventDefault();

    if (e.touches.length === 1 && !padState.isTwoFinger) {
        const t = e.touches[0];
        const dx = t.clientX - padState.lastX;
        const dy = t.clientY - padState.lastY;

        const dist = Math.hypot(t.clientX - padState.startX, t.clientY - padState.startY);
        if (dist > 8 && padState.dragTimer && !padState.isDragging) {
            clearTimeout(padState.dragTimer);
            padState.dragTimer = null;
        }

        const rect = touchpad.getBoundingClientRect();
        touchRipple.style.left = `${t.clientX - rect.left}px`;
        touchRipple.style.top = `${t.clientY - rect.top}px`;

        const speed = Math.hypot(dx, dy);
        const accel = 1 + Math.min(speed * 0.08, 3.0);

        padState.accX += dx * state.sensitivity * accel;
        padState.accY += dy * state.sensitivity * accel;

        const sendX = Math.round(padState.accX);
        const sendY = Math.round(padState.accY);

        if (sendX !== 0 || sendY !== 0) {
            sendMsg({ type: 'move', dx: sendX, dy: sendY });
            padState.accX -= sendX;
            padState.accY -= sendY;
        }

        padState.lastX = t.clientX;
        padState.lastY = t.clientY;

    } else if (e.touches.length === 2) {
        const currentY = (e.touches[0].clientY + e.touches[1].clientY) / 2;
        const deltaY = currentY - padState.lastTwoFingerY;
        const scrollDelta = Math.round(deltaY * 8);

        if (Math.abs(scrollDelta) >= 1) {
            sendMsg({ type: 'scroll', delta: scrollDelta });
            padState.lastTwoFingerY = currentY;
        }
    }
}, { passive: false });

touchpad.addEventListener('touchend', (e) => {
    clearTimeout(padState.dragTimer);
    touchRipple.style.display = 'none';
    const duration = Date.now() - padState.startTime;

    if (padState.isDragging) {
        padState.isDragging = false;
        sendMsg({ type: 'mouseup', button: 'left' });
        vibrate(20);
        return;
    }

    if (e.touches.length === 0) {
        if (!padState.isTwoFinger) {
            const dist = Math.hypot(padState.lastX - padState.startX, padState.lastY - padState.startY);
            if (duration < 240 && dist < 15) {
                sendMsg({ type: 'click', button: 'left' });
                vibrate(20);
            }
        } else {
            if (duration < 260) {
                sendMsg({ type: 'click', button: 'right' });
                vibrate(30);
            }
        }
        padState.isTwoFinger = false;
    }
}, { passive: false });

// Scroll Slider Strip
let scrollStartY = 0;
scrollSlider.addEventListener('touchstart', (e) => {
    if (e.touches.length > 0) scrollStartY = e.touches[0].clientY;
}, { passive: false });

scrollSlider.addEventListener('touchmove', (e) => {
    e.preventDefault();
    if (e.touches.length > 0) {
        const delta = e.touches[0].clientY - scrollStartY;
        sendMsg({ type: 'scroll', delta: -Math.round(delta * 10) });
        scrollStartY = e.touches[0].clientY;
    }
}, { passive: false });

// Mouse Buttons
btnLeftClick.addEventListener('touchstart', (e) => {
    e.preventDefault();
    btnLeftClick.classList.add('active');
    sendMsg({ type: 'mousedown', button: 'left' });
    vibrate(20);
});
btnLeftClick.addEventListener('touchend', (e) => {
    e.preventDefault();
    btnLeftClick.classList.remove('active');
    sendMsg({ type: 'mouseup', button: 'left' });
});

btnRightClick.addEventListener('touchstart', (e) => {
    e.preventDefault();
    btnRightClick.classList.add('active');
    sendMsg({ type: 'mousedown', button: 'right' });
    vibrate(25);
});
btnRightClick.addEventListener('touchend', (e) => {
    e.preventDefault();
    btnRightClick.classList.remove('active');
    sendMsg({ type: 'mouseup', button: 'right' });
});

btnMiddleClick.addEventListener('click', () => {
    sendMsg({ type: 'click', button: 'middle' });
    vibrate(20);
});

// PC Deck Keys & Hotkeys
document.querySelectorAll('[data-combo]').forEach(btn => {
    if (btn.classList.contains('quick-chip')) return;
    btn.addEventListener('click', () => {
        const combo = btn.getAttribute('data-combo').split(' ');
        if (combo.length === 2) {
            sendMsg({ type: 'combo', mod: combo[0], key: combo[1] });
        } else if (combo.length === 3) {
            sendMsg({ type: 'combo', mod: combo[0], mod2: combo[1], key: combo[2] });
        }
        vibrate(25);
    });
});

document.querySelectorAll('[data-key]').forEach(btn => {
    if (btn.classList.contains('quick-chip')) return;
    btn.addEventListener('click', () => {
        const key = btn.getAttribute('data-key');
        sendMsg({ type: 'key', key: key });
        vibrate(20);
    });
});

// --- Settings & Presets Management ---
document.querySelectorAll('.preset-btn').forEach(btn => {
    btn.addEventListener('click', () => {
        document.querySelectorAll('.preset-btn').forEach(b => b.classList.remove('active'));
        btn.classList.add('active');

        const q = parseInt(btn.getAttribute('data-quality'), 10);
        const sc = parseInt(btn.getAttribute('data-scale'), 10);
        const fps = parseInt(btn.getAttribute('data-fps'), 10);

        state.quality = q;
        state.scale = sc;
        state.targetFps = fps;

        document.getElementById('quality-slider').value = q;
        document.getElementById('fps-slider').value = fps;
        document.getElementById('quality-label').textContent = `${q}%`;
        document.getElementById('fps-label').textContent = `${fps} FPS`;
        document.getElementById('quality-mode-label').textContent = btn.textContent;
        if (btnQuickQuality) btnQuickQuality.textContent = btn.textContent.split(' ')[1] || '💎 HD';

        sendMsg({ type: 'config', quality: q, scale: sc, fps: fps });
        vibrate(20);
    });
});

const fpsSlider = document.getElementById('fps-slider');
if (fpsSlider) {
    fpsSlider.addEventListener('input', (e) => {
        const val = parseInt(e.target.value, 10);
        document.getElementById('fps-label').textContent = `${val} FPS`;
        sendMsg({ type: 'config', fps: val });
    });
}

const qualitySlider = document.getElementById('quality-slider');
if (qualitySlider) {
    qualitySlider.addEventListener('input', (e) => {
        const val = parseInt(e.target.value, 10);
        document.getElementById('quality-label').textContent = `${val}%`;
        sendMsg({ type: 'config', quality: val });
    });
}

const sensSlider = document.getElementById('sens-slider');
if (sensSlider) {
    sensSlider.addEventListener('input', (e) => {
        state.sensitivity = parseFloat(e.target.value);
        document.getElementById('sens-label').textContent = `${state.sensitivity}x`;
    });
}

const hapticToggle = document.getElementById('haptic-toggle');
if (hapticToggle) {
    hapticToggle.addEventListener('change', (e) => {
        state.haptic = e.target.checked;
    });
}

// Fullscreen
fullscreenBtn.addEventListener('click', () => {
    if (!document.fullscreenElement) {
        document.documentElement.requestFullscreen().catch(() => {});
        fullscreenBtn.textContent = '🗗';
    } else {
        document.exitFullscreen().catch(() => {});
        fullscreenBtn.textContent = '⛶';
    }
    vibrate(15);
});

// --- PIN Authentication Modal ---
function showPinModal(errText) {
    pinModal.classList.remove('hidden');
    if (errText) {
        pinError.textContent = errText;
        pinError.classList.remove('hidden');
    } else {
        pinError.classList.add('hidden');
    }
    pinInput.focus();
}

function hidePinModal() {
    pinModal.classList.add('hidden');
    pinError.classList.add('hidden');
}

btnSubmitPin.addEventListener('click', () => {
    const pin = pinInput.value.trim();
    if (pin.length === 4) {
        sessionStorage.setItem('remote_pin', pin);
        sendMsg({ type: 'auth', pin: pin });
        vibrate(20);
    }
});

pinInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
        btnSubmitPin.click();
    }
});

// Initialize on page load
window.addEventListener('DOMContentLoaded', () => {
    initWebSocket();
});
