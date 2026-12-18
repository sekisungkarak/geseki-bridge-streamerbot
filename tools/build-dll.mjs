#!/usr/bin/env node
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const PROJ_DIR = path.join(ROOT, 'src', 'GesekiBridge.StreamerBot');
const CSPROJ = path.join(PROJ_DIR, 'gesekibridge.csproj');
const DIST_DIR = path.join(ROOT, 'dist');
const OUT_DLL = path.join(DIST_DIR, 'gesekibridge.dll');
const OUT_SHA = path.join(DIST_DIR, 'gesekibridge.dll.sha256');

function readVersion() {
  const txt = fs.readFileSync(CSPROJ, 'utf8');
  const m = txt.match(/<Version>([^<]+)<\/Version>/);
  return m ? m[1].trim() : '0.1.0';
}

function hasDotnetSdk() {
  const r = spawnSync('dotnet', ['--list-sdks'], { encoding: 'utf8' });
  return r.status === 0 && (r.stdout || '').trim().length > 0;
}

function findCsc() {
  const candidates = [
    process.env.CSC_PATH,
    'C:\\Program Files (x86)\\Microsoft Visual Studio\\2022\\BuildTools\\MSBuild\\Current\\Bin\\Roslyn\\csc.exe',
    'C:\\Program Files\\Microsoft Visual Studio\\2022\\Community\\MSBuild\\Current\\Bin\\Roslyn\\csc.exe',
    'C:\\Program Files\\Microsoft Visual Studio\\2022\\Professional\\MSBuild\\Current\\Bin\\Roslyn\\csc.exe',
    'C:\\Program Files\\Microsoft Visual Studio\\2022\\Enterprise\\MSBuild\\Current\\Bin\\Roslyn\\csc.exe',
    'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe',
  ].filter(Boolean);
  for (const c of candidates) {
    if (fs.existsSync(c)) return c;
  }
  return null;
}

function findNewtonsoftJson() {
  const candidates = [
    process.env.NEWTONSOFT_JSON_DLL,
    process.env.STREAMERBOT_DIR ? path.join(process.env.STREAMERBOT_DIR, 'Newtonsoft.Json.dll') : null,
    'C:\\Streamer.bot\\Newtonsoft.Json.dll',
  ].filter(Boolean);
  for (const c of candidates) {
    if (fs.existsSync(c)) return c;
  }
  return null;
}

function writeShaFile(dllPath, shaPath) {
  const buf = fs.readFileSync(dllPath);
  const hash = crypto.createHash('sha256').update(buf).digest('hex');
  fs.writeFileSync(shaPath, `${hash}  gesekibridge.dll\n`, 'utf8');
  console.log(`[build-dll] Built ${dllPath} (${buf.length} bytes)`);
  console.log(`[build-dll] SHA-256: ${hash}`);
}

fs.mkdirSync(DIST_DIR, { recursive: true });
const version = readVersion();

if (hasDotnetSdk()) {
  console.log(`[build-dll] Building gesekibridge.dll v${version} with dotnet SDK...`);
  const r = spawnSync('dotnet', ['build', CSPROJ, '-c', 'Release', '--nologo'], {
    cwd: ROOT,
    stdio: 'inherit',
  });
  if (r.status !== 0) process.exit(r.status || 1);
  const built = path.join(PROJ_DIR, 'bin', 'Release', 'net472', 'gesekibridge.dll');
  if (!fs.existsSync(built)) {
    console.error(`[build-dll] Expected output not found: ${built}`);
    process.exit(1);
  }
  fs.copyFileSync(built, OUT_DLL);
  writeShaFile(OUT_DLL, OUT_SHA);
  process.exit(0);
}

if (process.platform === 'win32') {
  const csc = findCsc();
  if (!csc) {
    console.error('[build-dll] No dotnet SDK or csc.exe compiler found.');
    process.exit(1);
  }
  const newtonsoft = findNewtonsoftJson();
  if (!newtonsoft) {
    console.error('[build-dll] Could not find Newtonsoft.Json.dll. Set NEWTONSOFT_JSON_DLL env var.');
    process.exit(1);
  }

  const csFiles = fs
    .readdirSync(PROJ_DIR)
    .filter((f) => f.endsWith('.cs'))
    .sort()
    .map((f) => path.join(PROJ_DIR, f));

  const tmpAsmInfo = path.join(os.tmpdir(), `gesekibridge_asminfo_${process.pid}.cs`);
  const ver4 = version.split('.').length === 3 ? `${version}.0` : version;
  fs.writeFileSync(
    tmpAsmInfo,
    [
      'using System.Reflection;',
      `[assembly: AssemblyTitle("gesekibridge")]`,
      `[assembly: AssemblyProduct("Geseki Bridge Extension for Streamer.bot")]`,
      `[assembly: AssemblyCompany("Sekisungkarak")]`,
      `[assembly: AssemblyVersion("${ver4}")]`,
      `[assembly: AssemblyFileVersion("${ver4}")]`,
      `[assembly: AssemblyInformationalVersion("${version}")]`,
      '',
    ].join('\r\n'),
    'utf8'
  );

  console.log(`[build-dll] Building gesekibridge.dll v${version} with ${path.basename(csc)}...`);
  console.log(`[build-dll] Reference Newtonsoft.Json: ${newtonsoft}`);

  const args = [
    '/nologo',
    '/target:library',
    '/optimize+',
    '/deterministic',
    '/langversion:7.3',
    `/out:${OUT_DLL}`,
    `/r:${newtonsoft}`,
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Net.Http.dll',
    ...csFiles,
    tmpAsmInfo,
  ];
  const r = spawnSync(csc, args, { cwd: ROOT, encoding: 'utf8' });
  try {
    fs.unlinkSync(tmpAsmInfo);
  } catch {}
  if (r.stdout) process.stdout.write(r.stdout);
  if (r.stderr) process.stderr.write(r.stderr);
  if (r.status !== 0) process.exit(r.status || 1);

  writeShaFile(OUT_DLL, OUT_SHA);
  process.exit(0);
}

console.error('[build-dll] dotnet SDK is not installed on this host. Run on Windows PC or install dotnet-sdk-8.0.');
process.exit(1);
