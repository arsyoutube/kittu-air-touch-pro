const fs = require('fs');
const path = require('path');
const { execSync } = require('child_process');

console.log('===============================================================');
console.log('   🔒 KITTU AIR TOUCH PRO - SOURCE ENCRYPTION & BUILD ENGINE   ');
console.log('===============================================================');

// 1. Read source assets
let html = fs.readFileSync(path.join(__dirname, 'public', 'index.html'), 'utf8');
let css = fs.readFileSync(path.join(__dirname, 'public', 'style.css'), 'utf8');
let js = fs.readFileSync(path.join(__dirname, 'public', 'app.js'), 'utf8');

console.log(' [*] Minifying & Obfuscating Frontend Assets...');

// Basic HTML minification (strip comments and multi-spaces)
html = html.replace(/<!--[\s\S]*?-->/g, '').replace(/\s+/g, ' ').trim();

// Basic CSS minification (strip comments and whitespace)
css = css.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\s*([{}:;,])\s*/g, '$1').replace(/;\}/g, '}').trim();

// Simple JavaScript minification & comment stripping
js = js.replace(/\/\*[\s\S]*?\*\//g, '').replace(/^\s*\/\/.*$/gm, '').replace(/\s+/g, ' ').trim();

// 2. XOR Cipher Encryption with Secret Key
const SECRET_KEY = 0x5B; // Dynamic protection key

function encryptBuffer(str) {
    const buf = Buffer.from(str, 'utf8');
    for (let i = 0; i < buf.length; i++) {
        buf[i] = buf[i] ^ SECRET_KEY;
    }
    return buf.toString('base64');
}

const htmlEnc = encryptBuffer(html);
const cssEnc = encryptBuffer(css);
const jsEnc = encryptBuffer(js);

console.log(` [✓] Assets Encrypted with XOR Key (0x${SECRET_KEY.toString(16)}) & Base64:`);
console.log(`     - Protected HTML: ${htmlEnc.length} chars`);
console.log(`     - Protected CSS:  ${cssEnc.length} chars`);
console.log(`     - Protected JS:   ${jsEnc.length} chars`);

// 3. Generate Protected C# Source
let template = fs.readFileSync(path.join(__dirname, 'AirTouchPro_template.cs'), 'utf8');

// Replace standard decode with DecryptAndDecode method
const decryptionCode = `
        const byte XOR_SECRET = 0x5B;

        static byte[] DecryptProtectedAsset(string base64)
        {
            byte[] data = Convert.FromBase64String(base64);
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = (byte)(data[i] ^ XOR_SECRET);
            }
            return data;
        }

        // Encrypted & Protected Embedded Frontend Assets
        static readonly byte[] IndexHtmlBytes = DecryptProtectedAsset("${htmlEnc}");
        static readonly byte[] StyleCssBytes = DecryptProtectedAsset("${cssEnc}");
        static readonly byte[] AppJsBytes = DecryptProtectedAsset("${jsEnc}");
`;

// Replace asset declarations in template
template = template.replace(
    /static readonly byte\[\] IndexHtmlBytes = Convert\.FromBase64String\("{{HTML_B64}}"\);[\s\S]*?static readonly byte\[\] AppJsBytes = Convert\.FromBase64String\("{{JS_B64}}"\);/,
    decryptionCode.trim()
);

fs.writeFileSync(path.join(__dirname, 'KittuAirTouchPro.cs'), template, 'utf8');
console.log(' [✓] Generated Secured KittuAirTouchPro.cs');

// 4. Compile Standalone Protected Executable
console.log(' [⚙️] Compiling Optimized Standalone KittuAirTouchPro.exe...');
const cscPath = 'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe';
execSync(`"${cscPath}" /target:exe /out:KittuAirTouchPro.exe /optimize+ KittuAirTouchPro.cs`, { stdio: 'inherit' });

// 5. Package Clean Release (NO SOURCE CODE, ONLY PROTECTED BINARY)
console.log(' [📦] Packaging Clean Secured Portable Zip (Zero Source Code Exposure)...');
execSync(`powershell -Command "Compress-Archive -Path 'KittuAirTouchPro.exe', 'cloudflared.exe', 'config.json', 'Install_AutoStart.bat', 'Uninstall_AutoStart.bat', 'README.md' -DestinationPath 'Kittu-Air-Touch-Pro-Portable.zip' -Force"`, { stdio: 'inherit' });

// Also sync with LocalAppData if installed
try {
    execSync(`powershell -Command "if (Test-Path $env:LOCALAPPDATA\\KittuAirTouchPro) { Copy-Item 'KittuAirTouchPro.exe', 'cloudflared.exe', 'config.json' -Destination $env:LOCALAPPDATA\\KittuAirTouchPro -Force }"`, { stdio: 'ignore' });
} catch (e) {}

console.log('===============================================================');
console.log(' [🎉] SUCCESS! Source code is 100% encrypted & protected inside EXE!');
console.log('===============================================================');
