const http = require('http');
const express = require('express');
const { WebSocketServer } = require('ws');
const { spawn } = require('child_process');
const net = require('net');
const path = require('path');
const fs = require('fs');
const qrcode = require('qrcode-terminal');

const PORT = 3000;
const TCP_PORT = 3001;

const app = express();
const server = http.createServer(app);
const wss = new WebSocketServer({ server });

const SESSION_PIN = Math.floor(1000 + Math.random() * 9000).toString();
let activeTunnelUrl = `http://localhost:${PORT}?pin=${SESSION_PIN}`;
let screenResolution = { width: 1920, height: 1080 };
let connectedClients = 0;

app.use(express.json());
app.use(express.static(path.join(__dirname, 'public')));

// 1. Native Windows Remote Engine Process
const remoteEnginePath = path.join(__dirname, 'RemoteEngine.exe');
let engineProcess = null;
let tcpSocket = null;
let isReconnectingTcp = false;

function startRemoteEngine() {
    try {
        if (!fs.existsSync(remoteEnginePath)) {
            console.log(' [⚙️] Compiling RemoteEngine.exe...');
            const cscPath = 'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe';
            const compile = spawn(cscPath, ['/target:exe', `/out:${remoteEnginePath}`, '/optimize+', path.join(__dirname, 'RemoteEngine.cs')], {
                windowsHide: true
            });
            compile.on('close', (code) => {
                if (code === 0) {
                    console.log(' [✓] RemoteEngine.exe compiled successfully.');
                    spawnEngine();
                } else {
                    console.error(' [❌] Failed to compile RemoteEngine.cs (code: ' + code + ')');
                }
            });
        } else {
            spawnEngine();
        }
    } catch (err) {
        console.error('Failed to start RemoteEngine:', err);
    }
}

function spawnEngine() {
    try {
        engineProcess = spawn(remoteEnginePath, [TCP_PORT.toString()], {
            stdio: ['pipe', 'pipe', 'pipe'],
            windowsHide: true
        });

        engineProcess.stdout.on('data', (data) => {
            const lines = data.toString().split('\n');
            for (let line of lines) {
                line = line.trim();
                if (line.startsWith('SCREEN_RES:')) {
                    const parts = line.replace('SCREEN_RES:', '').split('x');
                    if (parts.length === 2) {
                        screenResolution = {
                            width: parseInt(parts[0], 10) || 1920,
                            height: parseInt(parts[1], 10) || 1080
                        };
                        console.log(` [🖥️] Screen Resolution Detected: ${screenResolution.width}x${screenResolution.height}`);
                    }
                } else if (line.startsWith('TCP_READY:')) {
                    console.log(' [⚡] Native Engine TCP Stream Ready on port ' + TCP_PORT);
                    connectToEngineTcp();
                }
            }
        });

        engineProcess.stderr.on('data', (data) => {
            console.error(' [Engine Error]', data.toString().trim());
        });

        engineProcess.on('close', () => {
            console.log(' [!] RemoteEngine closed, restarting in 1s...');
            setTimeout(startRemoteEngine, 1000);
        });
    } catch (e) {
        console.error('Error spawning engine:', e);
    }
}

function connectToEngineTcp() {
    if (tcpSocket) {
        try { tcpSocket.destroy(); } catch (e) {}
    }

    tcpSocket = net.connect({ port: TCP_PORT, host: '127.0.0.1' }, () => {
        console.log(' [✓] Node.js connected to Native Screen Stream.');
        isReconnectingTcp = false;
        sendEngineCommand('stream on');
    });

    let buffer = Buffer.alloc(0);
    let expectedLength = -1;

    tcpSocket.on('data', (chunk) => {
        buffer = Buffer.concat([buffer, chunk]);

        while (true) {
            if (expectedLength === -1) {
                if (buffer.length < 4) break;
                expectedLength = buffer.readUInt32BE(0);
                buffer = buffer.subarray(4);
            }

            if (expectedLength !== -1) {
                if (buffer.length < expectedLength) break;

                const frameData = buffer.subarray(0, expectedLength);
                buffer = buffer.subarray(expectedLength);
                expectedLength = -1;

                broadcastScreenFrame(frameData);
            }
        }
    });

    tcpSocket.on('error', (err) => {
        if (!isReconnectingTcp) {
            isReconnectingTcp = true;
            setTimeout(connectToEngineTcp, 1000);
        }
    });

    tcpSocket.on('close', () => {
        if (!isReconnectingTcp) {
            isReconnectingTcp = true;
            setTimeout(connectToEngineTcp, 1000);
        }
    });
}

function sendEngineCommand(cmd) {
    if (tcpSocket && !tcpSocket.destroyed) {
        try {
            tcpSocket.write(cmd + '\n');
        } catch (e) {}
    } else if (engineProcess && engineProcess.stdin && !engineProcess.stdin.destroyed) {
        try {
            engineProcess.stdin.write(cmd + '\n');
        } catch (e) {}
    }
}

function broadcastScreenFrame(frameBuffer) {
    if (connectedClients === 0) return;

    for (const client of wss.clients) {
        if (client.readyState === 1 && client.isAuthenticated) {
            // ZERO-LAG BUFFER BLOAT PREVENTION:
            // Only send if the socket buffer is completely clear (0 bytes in queue).
            // If the phone is still receiving the previous frame, drop intermediary frames
            // so the phone ALWAYS receives the absolute latest live frame instantly without queue delay!
            if (client.bufferedAmount === 0) {
                client.send(frameBuffer, { binary: true });
            }
        }
    }
}

function processClientCommand(data) {
    if (!data || !data.type) return;

    switch (data.type) {
        case 'abs_click': // Direct Touch-to-Click on Screen
            if (typeof data.x === 'number' && typeof data.y === 'number') {
                const px = Math.round(data.x * screenResolution.width);
                const py = Math.round(data.y * screenResolution.height);
                sendEngineCommand(`abs_click ${px} ${py} ${data.button || 'left'}`);
            }
            break;

        case 'abs_move': // Move cursor to exact spot on screen
            if (typeof data.x === 'number' && typeof data.y === 'number') {
                const px = Math.round(data.x * screenResolution.width);
                const py = Math.round(data.y * screenResolution.height);
                sendEngineCommand(`abs_move ${px} ${py}`);
            }
            break;

        case 'abs_down':
            if (typeof data.x === 'number' && typeof data.y === 'number') {
                const px = Math.round(data.x * screenResolution.width);
                const py = Math.round(data.y * screenResolution.height);
                sendEngineCommand(`abs_move ${px} ${py}`);
                sendEngineCommand(`d ${data.button || 'left'}`);
            }
            break;

        case 'abs_up':
            if (typeof data.x === 'number' && typeof data.y === 'number') {
                const px = Math.round(data.x * screenResolution.width);
                const py = Math.round(data.y * screenResolution.height);
                sendEngineCommand(`abs_move ${px} ${py}`);
                sendEngineCommand(`u ${data.button || 'left'}`);
            }
            break;

        case 'move': // Relative trackpad move
            if (typeof data.dx === 'number' && typeof data.dy === 'number') {
                sendEngineCommand(`m ${Math.round(data.dx)} ${Math.round(data.dy)}`);
            }
            break;

        case 'click':
            sendEngineCommand(`c ${data.button || 'left'}`);
            break;

        case 'mousedown':
            sendEngineCommand(`d ${data.button || 'left'}`);
            break;

        case 'mouseup':
            sendEngineCommand(`u ${data.button || 'left'}`);
            break;

        case 'scroll':
            if (typeof data.delta === 'number') {
                sendEngineCommand(`s ${Math.round(data.delta)}`);
            }
            break;

        case 'key':
            if (data.key) {
                sendEngineCommand(`k ${data.key}`);
            }
            break;

        case 'combo':
            if (data.mod && data.key) {
                if (data.mod2) {
                    sendEngineCommand(`combo ${data.mod} ${data.mod2} ${data.key}`);
                } else {
                    sendEngineCommand(`combo ${data.mod} ${data.key}`);
                }
            }
            break;

        case 'text':
            if (data.text) {
                sendEngineCommand(`t ${data.text}`);
            }
            break;

        case 'config': // Quality / Scale / FPS config
            if (typeof data.quality === 'number') sendEngineCommand(`quality ${data.quality}`);
            if (typeof data.scale === 'number') sendEngineCommand(`scale ${data.scale}`);
            if (typeof data.fps === 'number') sendEngineCommand(`fps ${data.fps}`);
            break;
    }
}

// 2. HTTP Endpoints
app.get('/api/info', (req, res) => {
    res.json({
        ok: true,
        pin: SESSION_PIN,
        screen: screenResolution,
        url: activeTunnelUrl,
        clients: connectedClients
    });
});

// 3. WebSocket Server
wss.on('connection', (ws, req) => {
    const urlParams = new URLSearchParams((req.url || '').split('?')[1]);
    const pinFromUrl = urlParams.get('pin');

    ws.isAuthenticated = (pinFromUrl === SESSION_PIN);
    connectedClients++;

    console.log(` [📱] Client Connected. Total Active: ${connectedClients}`);

    ws.send(JSON.stringify({
        type: 'init',
        authenticated: ws.isAuthenticated,
        screen: screenResolution,
        pinRequired: !ws.isAuthenticated
    }));

    ws.on('message', (msg) => {
        try {
            const data = JSON.parse(msg.toString());

            if (data.type === 'auth') {
                if (data.pin === SESSION_PIN) {
                    ws.isAuthenticated = true;
                    ws.send(JSON.stringify({ type: 'auth_success', screen: screenResolution }));
                    console.log(' [🔑] Client authenticated successfully with PIN.');
                } else {
                    ws.send(JSON.stringify({ type: 'auth_failed', message: 'Invalid PIN' }));
                }
                return;
            }

            if (!ws.isAuthenticated) {
                ws.send(JSON.stringify({ type: 'auth_required' }));
                return;
            }

            if (data.type === 'ping') {
                ws.send(JSON.stringify({ type: 'pong', time: data.time }));
                return;
            }

            processClientCommand(data);
        } catch (e) {}
    });

    ws.on('close', () => {
        connectedClients = Math.max(0, connectedClients - 1);
        console.log(` [✖] Client Disconnected. Total Active: ${connectedClients}`);
    });
});

// 4. Cloudflare Tunnel for WAN / Remote Access over Any Internet
function startCloudflareTunnel(port) {
    return new Promise((resolve) => {
        const cloudflaredPath = path.join(__dirname, 'cloudflared.exe');
        if (!fs.existsSync(cloudflaredPath)) {
            console.log(' [!] cloudflared.exe not found. Running in Local Mode only.');
            return resolve(null);
        }

        try {
            const cfProcess = spawn(cloudflaredPath, ['tunnel', '--url', `http://localhost:${port}`, '--http-host-header', 'localhost'], {
                stdio: ['ignore', 'pipe', 'pipe'],
                windowsHide: true
            });

            let resolved = false;
            const timeout = setTimeout(() => {
                if (!resolved) {
                    resolved = true;
                    resolve(null);
                }
            }, 12000);

            const parseOutput = (data) => {
                const text = data.toString();
                const match = text.match(/https:\/\/[a-zA-Z0-9-]+\.trycloudflare\.com/);
                if (match && !resolved) {
                    resolved = true;
                    clearTimeout(timeout);
                    resolve({ url: match[0], process: cfProcess });
                }
            };

            cfProcess.stdout.on('data', parseOutput);
            cfProcess.stderr.on('data', parseOutput);

            cfProcess.on('error', () => {
                if (!resolved) {
                    resolved = true;
                    clearTimeout(timeout);
                    resolve(null);
                }
            });
        } catch (e) {
            resolve(null);
        }
    });
}

// 5. Server Startup
startRemoteEngine();

server.listen(PORT, async () => {
    console.clear();
    console.log('================================================================');
    console.log('       ⚡ AIRTOUCH PRO: REMOTE DESKTOP & SCREEN CONTROLLER      ');
    console.log('================================================================');
    console.log(` [🔑] Session PIN: ${SESSION_PIN}`);
    console.log(' [🌐] Initializing Secure Global Online Link (Cloudflare Tunnel)...');

    const cf = await startCloudflareTunnel(PORT);
    if (cf && cf.url) {
        activeTunnelUrl = `${cf.url}?pin=${SESSION_PIN}`;
    } else {
        activeTunnelUrl = `http://localhost:${PORT}?pin=${SESSION_PIN}`;
    }

    console.log('\n----------------------------------------------------------------');
    console.log(' [✨] REMOTE ACCESS LINK IS READY:');
    console.log(` [🔗] Mobile me yeh Link kholein (Any 4G/5G/Wi-Fi):`);
    console.log(`      ${activeTunnelUrl}`);
    console.log('----------------------------------------------------------------');
    console.log(' [📷] Ya apne Phone Camera se QR Code scan karein:\n');

    qrcode.generate(activeTunnelUrl, { small: true });

    console.log('----------------------------------------------------------------');
    console.log(' [💡] Features: Live Screen Mirroring + Touch-to-Click + Keyboard');
    console.log('================================================================\n');
});
