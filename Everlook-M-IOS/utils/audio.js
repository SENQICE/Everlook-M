let ctx;
let lastTime =0;
let noProgCount =0;
const CHECK_MS =5000;
const MAX_NO_PROG =2;
let hlsInstance = null;

function createFallbackAudio() {
 const audio = new Audio();
 audio.preload = 'none';
 audio.crossOrigin = 'anonymous';
 // polyfill stop()
 if (typeof audio.stop !== 'function') {
 audio.stop = () => { try { audio.pause(); audio.currentTime =0; } catch (_) {} };
 }
 return audio;
}

export function getAudio() {
 if (!ctx) {
 try {
 if (typeof uni !== 'undefined' && typeof uni.createInnerAudioContext === 'function') {
 ctx = uni.createInnerAudioContext();
 ctx.autoplay = false;
 // H5 may not support obeyMuteSwitch, ignore safely
 try { ctx.obeyMuteSwitch = false; } catch (_) {}
 // Align stop behavior
 if (typeof ctx.stop !== 'function' && typeof ctx.pause === 'function') {
 ctx.stop = () => { try { ctx.pause(); ctx.seek && ctx.seek(0); } catch (_) {} };
 }
 ctx.onError && ctx.onError(err => console.log('audio error', err));
 } else {
 ctx = createFallbackAudio();
 }
 } catch {
 ctx = createFallbackAudio();
 }
 }
 return ctx;
}

function loadScript(src) {
 return new Promise((resolve, reject) => {
 const s = document.createElement('script');
 s.src = src; s.async = true; s.onload = () => resolve(); s.onerror = reject;
 document.head.appendChild(s);
 });
}

export async function playUrl(url, volume) {
 const a = getAudio();
 try { a.volume = volume ?? a.volume; } catch {}
 const isHls = /\.m3u8(\?|$)/i.test(url);

 if (typeof window !== 'undefined' && isHls) {
 const canNative = a.canPlayType && a.canPlayType('application/vnd.apple.mpegurl');
 if (canNative) {
 a.src = url;
 return a.play();
 }
 if (!window.Hls) {
 try { await loadScript('https://cdn.jsdelivr.net/npm/hls.js@latest'); } catch (e) { console.warn('load hls.js failed', e); }
 }
 if (window.Hls && window.Hls.isSupported()) {
 if (hlsInstance) { try { hlsInstance.destroy(); } catch {} hlsInstance = null; }
 hlsInstance = new window.Hls({ enableWorker: true });
 hlsInstance.loadSource(url);
 hlsInstance.attachMedia(a);
 return new Promise((resolve) => {
 const onStart = () => { a.play().then(resolve).catch(()=>resolve()); cleanup(); };
 const cleanup = () => {
 try { hlsInstance.off(window.Hls.Events.MANIFEST_PARSED, onStart); } catch {}
 };
 hlsInstance.on(window.Hls.Events.MANIFEST_PARSED, onStart);
 });
 }
 }
 a.src = url;
 return a.play();
}

export function stopAudio() {
 if (hlsInstance) { try { hlsInstance.destroy(); } catch {} hlsInstance = null; }
 const a = getAudio();
 try { a.stop ? a.stop() : a.pause(); } catch {}
}

let checkTimer;
export function startProgressCheck(onReconnecting) {
 stopProgressCheck();
 lastTime =0;
 noProgCount =0;
 checkTimer = setInterval(() => {
 const a = getAudio();
 let cur =0;
 try { cur = a.currentTime ||0; } catch { cur =0; }
 if (Math.abs(cur - lastTime) <0.001) {
 noProgCount++;
 if (noProgCount >= MAX_NO_PROG) {
 noProgCount =0;
 onReconnecting && onReconnecting();
 const src = (a.src || '');
 stopAudio();
 try { a.src = ''; } catch {}
 if (src) { playUrl(src, a.volume).catch(()=>{}); }
 }
 } else {
 noProgCount =0;
 lastTime = cur;
 }
 }, CHECK_MS);
}
export function stopProgressCheck() {
 if (checkTimer) { clearInterval(checkTimer); checkTimer = null; }
}