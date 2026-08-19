const fs = require('fs');
const path = require('path');

console.log(' [*] Generating self-contained index.php...');

// Read frontend assets
let html = fs.readFileSync(path.join(__dirname, 'public', 'index.html'), 'utf8');
let css = fs.readFileSync(path.join(__dirname, 'public', 'style.css'), 'utf8');
let js = fs.readFileSync(path.join(__dirname, 'public', 'app.js'), 'utf8');

// Minify
html = html.replace(/<!--[\s\S]*?-->/g, '').replace(/\s+/g, ' ').trim();
css = css.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\s*([{}:;,])\s*/g, '$1').replace(/;\}/g, '}').trim();
js = js.replace(/\/\*[\s\S]*?\*\//g, '').replace(/^\s*\/\/.*$/gm, '').replace(/\s+/g, ' ').trim();

// XOR encryption
const SECRET_KEY = 0x5B;
function encryptBuffer(str) {
    const buf = Buffer.from(str, 'utf8');
    for (let i = 0; i < buf.length; i++) {
        buf[i] = buf[i] ^ SECRET_KEY;
    }
    return buf.toString('base64');
}

const htmlB64 = encryptBuffer(html);
const cssB64 = encryptBuffer(css);
const jsB64 = encryptBuffer(js);

const phpContent = `<?php
/**
 * ⚡ Kittu Air Touch Pro - Single-File PHP Web Client
 * 
 * Features:
 * - 100% Self-Contained (HTML, CSS, JS embedded & encrypted inside PHP)
 * - Zero external asset dependencies
 * - Auto-decodes in-memory via XOR+Base64
 * - Compatible with PHP 5.6, 7.x, 8.x, XAMPP, cPanel, Nginx & Apache
 */

// XOR Decryption Function
function decrypt_kittu_asset($base64_str, $key = 0x5B) {
    $data = base64_decode($base64_str);
    $len = strlen($data);
    $output = '';
    for ($i = 0; $i < $len; $i++) {
        $output .= chr(ord($data[$i]) ^ $key);
    }
    return $output;
}

// Encrypted Assets
$enc_html = '${htmlB64}';
$enc_css  = '${cssB64}';
$enc_js   = '${jsB64}';

$html = decrypt_kittu_asset($enc_html);
$css  = decrypt_kittu_asset($enc_css);
$js   = decrypt_kittu_asset($enc_js);

// Inject inline CSS and JS directly for a 100% single-file portable response
$html = str_replace('<link rel="stylesheet" href="style.css">', '<style>' . $css . '</style>', $html);
$html = str_replace('<script src="app.js"></script>', '<script>' . $js . '</script>', $html);

// Send clean headers and output HTML
header('Content-Type: text/html; charset=UTF-8');
header('X-Frame-Options: SAMEORIGIN');
header('X-Content-Type-Options: nosniff');
echo $html;
exit;
?>
`;

fs.writeFileSync(path.join(__dirname, 'index.php'), phpContent, 'utf8');
console.log(' [✓] Generated index.php successfully!');
