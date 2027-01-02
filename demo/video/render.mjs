// node video/render.mjs                 full film to out/codeeditor-launch.mp4
// Add --store for the Microsoft Store trailer: out/codeeditor-store-trailer.mp4 and its PNG thumbnail.
// node video/render.mjs --stills 5,9.5  JPEG stills to work/stills for review
import fs from 'node:fs'; import path from 'node:path'; import { spawn, execFileSync } from 'node:child_process'; import { pathToFileURL } from 'node:url';
import puppeteer from 'puppeteer-core';
const root = path.join(import.meta.dirname, '..'), work = path.join(root, 'work'), FPS = 60, WORKERS = 8;
const store = process.argv.includes('--store');
const ff = path.join(root, 'tools', 'ffmpeg.exe');
const chrome = process.env.CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe';
const clips = fs.readdirSync(path.join(work, 'takes')).filter(f => f.endsWith('.mkv')).map(f => f.slice(0, -4));
const exec = (args) => new Promise((ok, no) => spawn(ff, args, { stdio: ['ignore', 'ignore', 'inherit'] }).on('exit', c => c ? no(new Error('ffmpeg ' + c)) : ok()));

// Takes become numbered JPEGs, so any frame can be shown at any time.
const marks = {}, counts = {};
await Promise.all(clips.map(async c => {
  const dir = path.join(work, 'frames', c), take = path.join(work, 'takes', c + '.mkv');
  if (!fs.existsSync(dir) || fs.statSync(dir).mtimeMs < fs.statSync(take).mtimeMs) {
    fs.rmSync(dir, { recursive: true, force: true }); fs.mkdirSync(dir, { recursive: true });
    await exec(['-v', 'error', '-threads', '2', '-i', take, '-q:v', '2', path.join(dir, '%05d.jpg')]);
  }
  marks[c] = JSON.parse(fs.readFileSync(path.join(work, 'takes', c + '.json'))); counts[c] = fs.readdirSync(dir).length;
}));
fs.writeFileSync(path.join(import.meta.dirname, 'marks.js'), `const MARKS=${JSON.stringify(marks)},COUNTS=${JSON.stringify(counts)};\n`);

async function open() {
  const browser = await puppeteer.launch({ executablePath: chrome, headless: true, args: ['--allow-file-access-from-files', '--force-color-profile=srgb', '--hide-scrollbars'] });
  const page = await browser.newPage(); await page.setViewport({ width: 1920, height: 1080 });
  page.on('pageerror', e => { console.error('PAGE', e.message); process.exitCode = 1; });
  await page.goto(pathToFileURL(path.join(import.meta.dirname, 'index.html')).href + (store ? '?cut=store' : ''));
  await page.evaluate(() => Promise.all([document.fonts.load('20px Hack'), document.fonts.load('700 20px Hack')]));
  return { browser, page };
}
const shoot = async (page, t, quality = 96) => { await page.evaluate(x => window.seek(x), t); return page.screenshot({ type: 'jpeg', quality, optimizeForSpeed: true }); };

const at = process.argv.indexOf('--stills');
if (at > 0) {
  const { browser, page } = await open(), dir = path.join(work, 'stills'); fs.rmSync(dir, { recursive: true, force: true }); fs.mkdirSync(dir, { recursive: true });
  let i = 0; for (const t of process.argv[at + 1].split(',').map(Number)) fs.writeFileSync(path.join(dir, `${String(++i).padStart(3, '0')}.jpg`), await shoot(page, t, 90));
  await browser.close();
} else {
  const first = await open(), total = Math.round(await first.page.evaluate(() => window.DURATION) * FPS); await first.browser.close();
  const seg = i => path.join(work, `${store ? 'store-' : ''}seg${i}.mp4`), started = Date.now(); let done = 0;
  await Promise.all(Array.from({ length: WORKERS }, async (_, i) => {
    const { browser, page } = await open(), from = Math.floor(total * i / WORKERS), to = Math.floor(total * (i + 1) / WORKERS);
    const enc = spawn(ff, ['-v', 'error', '-y', '-f', 'image2pipe', '-c:v', 'mjpeg', '-framerate', FPS, '-i', '-', '-vf', 'scale=flags=accurate_rnd+full_chroma_int+full_chroma_inp:in_range=full:out_range=tv:in_color_matrix=bt601:out_color_matrix=bt709,format=yuv420p',
      '-c:v', 'h264_amf', '-usage', 'transcoding', '-quality', 'quality', '-rc', 'cqp', '-qp_i', store ? '10' : '17', '-qp_p', store ? '12' : '19', '-g', '60', '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', seg(i)].map(String), { stdio: ['pipe', 'inherit', 'inherit'] });
    const closed = new Promise((ok, no) => enc.on('exit', c => c ? no(new Error('encode ' + c)) : ok()));
    for (let f = from; f < to; f++) { if (!enc.stdin.write(await shoot(page, f / FPS))) await new Promise(r => enc.stdin.once('drain', r)); if (++done % 600 === 0) console.log(`${done}/${total} ${((Date.now() - started) / 1000).toFixed(0)} s`); }
    enc.stdin.end(); await closed; await browser.close();
  }));
  fs.writeFileSync(path.join(work, 'segs.txt'), Array.from({ length: WORKERS }, (_, i) => `file '${path.basename(seg(i))}'`).join('\n'));
  fs.mkdirSync(path.join(root, 'out'), { recursive: true });
  if (store) {
    // Partner Center asks for High profile, 2 B-frames, a closed GOP of half the frame rate, 50 Mbps and 384 kbps audio.
    execFileSync(ff, ['-v', 'error', '-y', '-f', 'concat', '-i', path.join(work, 'segs.txt'), '-i', path.join(work, 'music-store.wav'),
      '-c:v', 'libx264', '-preset', 'medium', '-profile:v', 'high', '-level', '4.2', '-pix_fmt', 'yuv420p', '-b:v', '50M', '-maxrate', '60M', '-bufsize', '60M',
      '-x264-params', 'keyint=30:min-keyint=30:scenecut=0:bframes=2:b-adapt=0:open-gop=0:cabac=1', '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709',
      '-af', 'loudnorm=I=-16:TP=-1.5:LRA=9', '-ar', '48000', '-c:a', 'aac', '-b:a', '384k', '-shortest', '-movflags', '+faststart', path.join(root, 'out', 'codeeditor-store-trailer.mp4')], { stdio: 'inherit' });
    const { browser, page } = await open(); await page.evaluate(() => window.seek(3.4));
    await page.screenshot({ type: 'png', path: path.join(root, '..', 'StoreAssets', 'trailer-thumbnail.png') }); await browser.close();
  } else execFileSync(ff, ['-v', 'error', '-y', '-f', 'concat', '-i', path.join(work, 'segs.txt'), '-i', path.join(work, 'music.wav'), '-c:v', 'copy', '-af', 'loudnorm=I=-15:TP=-1.5:LRA=9', '-ar', '48000', '-c:a', 'aac', '-b:a', '256k', '-shortest', '-movflags', '+faststart', path.join(root, 'out', 'codeeditor-launch.mp4')], { stdio: 'inherit' });
  console.log('done', ((Date.now() - started) / 1000).toFixed(0), 's');
}
