const fs = require('fs');
const path = require('path');
const { execSync } = require('child_process');

console.log(' [*] Reading assets (index.html, style.css, app.js)...');
const htmlB64 = fs.readFileSync(path.join(__dirname, 'public', 'index.html')).toString('base64');
const cssB64 = fs.readFileSync(path.join(__dirname, 'public', 'style.css')).toString('base64');
const jsB64 = fs.readFileSync(path.join(__dirname, 'public', 'app.js')).toString('base64');

console.log(' [*] Generating KittuAirTouchPro.cs from template...');
let template = fs.readFileSync(path.join(__dirname, 'AirTouchPro_template.cs'), 'utf8');

template = template.replace('{{HTML_B64}}', htmlB64);
template = template.replace('{{CSS_B64}}', cssB64);
template = template.replace('{{JS_B64}}', jsB64);

fs.writeFileSync(path.join(__dirname, 'KittuAirTouchPro.cs'), template, 'utf8');
console.log(' [✓] KittuAirTouchPro.cs generated successfully.');

console.log(' [⚙️] Compiling KittuAirTouchPro.exe using .NET Framework csc.exe...');
const cscPath = 'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe';
execSync(`"${cscPath}" /target:exe /out:KittuAirTouchPro.exe /optimize+ KittuAirTouchPro.cs`, { stdio: 'inherit' });

console.log(' [📦] Packaging Kittu-Air-Touch-Pro-Portable.zip...');
execSync(`powershell -Command "Compress-Archive -Path 'KittuAirTouchPro.exe', 'cloudflared.exe', 'config.json', 'Install_AutoStart.bat', 'Uninstall_AutoStart.bat', 'README.md' -DestinationPath 'Kittu-Air-Touch-Pro-Portable.zip' -Force"`, { stdio: 'inherit' });

console.log(' [🎉] SUCCESS! Standalone KittuAirTouchPro.exe and Kittu-Air-Touch-Pro-Portable.zip are ready!');
