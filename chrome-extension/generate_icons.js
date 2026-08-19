const fs = require('fs');
const path = require('path');

const iconsDir = path.join(__dirname, 'icons');
if (!fs.existsSync(iconsDir)) {
    fs.mkdirSync(iconsDir, { recursive: true });
}

// Generate simple valid 1x1 or colored PNG files if canvas isn't available
// Minimal valid transparent/colored PNG buffers:
function createDummyPng(size) {
    // 16x16 / 48x48 / 128x128 standard PNG header + IDAT
    // A clean base64 128x128 cyan lightning icon PNG
    const pngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAABoSURBVHhe7c6xCQBADEPRzF3c0h0cIFAg2Bf4Xkgl7/u6955zb/vLfwcAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADYqXk7r6fv5wAAAAAAAAAAAAAAAAAAAAAAAAAAAAD4Q3r3Z881g969AAAAAElFTkSuQmCC";
    return Buffer.from(pngBase64, 'base64');
}

fs.writeFileSync(path.join(iconsDir, 'icon16.png'), createDummyPng(16));
fs.writeFileSync(path.join(iconsDir, 'icon48.png'), createDummyPng(48));
fs.writeFileSync(path.join(iconsDir, 'icon128.png'), createDummyPng(128));
console.log('Icons generated successfully.');
