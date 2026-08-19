document.addEventListener('DOMContentLoaded', () => {
    const statusIndicator = document.getElementById('status-indicator');
    const offlineBanner = document.getElementById('offline-banner');
    const activeCard = document.getElementById('active-card');
    const linkInput = document.getElementById('link-input');
    const copyBtn = document.getElementById('copy-btn');
    const pinDisplay = document.getElementById('pin-display');
    const clientsDisplay = document.getElementById('clients-display');
    const openLinkBtn = document.getElementById('open-link-btn');
    const qrcodeContainer = document.getElementById('qrcode');

    let currentQr = null;
    let serverUrl = 'http://localhost:3000';

    async function checkServerStatus() {
        try {
            const res = await fetch('http://localhost:3000/api/ping');
            if (res.ok) {
                const data = await res.json();
                statusIndicator.className = 'status-pill online';
                statusIndicator.textContent = 'Server Online';
                offlineBanner.classList.add('hidden');
                activeCard.classList.remove('hidden');

                const pin = data.pin || '----';
                pinDisplay.textContent = pin;

                // Check info for tunnel URL or local URL
                try {
                    const infoRes = await fetch('http://localhost:3000/api/info');
                    if (infoRes.ok) {
                        const infoData = await infoRes.json();
                        serverUrl = infoData.url || `http://localhost:3000?pin=${pin}`;
                    } else {
                        serverUrl = `http://localhost:3000?pin=${pin}`;
                    }
                } catch (e) {
                    serverUrl = `http://localhost:3000?pin=${pin}`;
                }

                linkInput.value = serverUrl;

                // Render QR Code
                if (!currentQr) {
                    currentQr = new QRCode(qrcodeContainer, {
                        text: serverUrl,
                        width: 140,
                        height: 140,
                        colorDark: "#0b0f19",
                        colorLight: "#ffffff",
                        correctLevel: 1
                    });
                } else {
                    currentQr.makeCode(serverUrl);
                }
            } else {
                throw new Error('Offline');
            }
        } catch (e) {
            statusIndicator.className = 'status-pill offline';
            statusIndicator.textContent = 'Server Offline';
            offlineBanner.classList.remove('hidden');
            activeCard.classList.add('hidden');
            linkInput.value = 'Server offline (Run start.bat)';
            pinDisplay.textContent = '----';
        }
    }

    copyBtn.addEventListener('click', () => {
        if (linkInput.value && !linkInput.value.includes('offline')) {
            navigator.clipboard.writeText(linkInput.value);
            copyBtn.textContent = '✓';
            setTimeout(() => { copyBtn.textContent = '📋'; }, 1500);
        }
    });

    openLinkBtn.addEventListener('click', () => {
        chrome.tabs.create({ url: linkInput.value || 'http://localhost:3000' });
    });

    // Check status on open and every 3 seconds
    checkServerStatus();
    setInterval(checkServerStatus, 3000);
});
