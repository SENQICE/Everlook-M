let ctx;
let lastTime = 0;
let noProgCount = 0;
const CHECK_MS = 5000;
const MAX_NO_PROG = 2;

export function getAudio() {
  if (!ctx) {
    ctx = uni.createInnerAudioContext();
    ctx.autoplay = false;
    ctx.obeyMuteSwitch = false;
    ctx.onError(err => console.log('audio error', err));
  }
  return ctx;
}

let checkTimer;
export function startProgressCheck(onReconnecting) {
  stopProgressCheck();
  lastTime = 0;
  noProgCount = 0;
  checkTimer = setInterval(() => {
    const a = getAudio();
    const cur = a.currentTime || 0;
    if (Math.abs(cur - lastTime) < 0.001) {
      noProgCount++;
      if (noProgCount >= MAX_NO_PROG) {
        noProgCount = 0;
        onReconnecting && onReconnecting();
        const src = a.src;
        a.stop();
        a.src = '';
        a.src = src;
        a.play();
      }
    } else {
      noProgCount = 0;
      lastTime = cur;
    }
  }, CHECK_MS);
}
export function stopProgressCheck() {
  if (checkTimer) { clearInterval(checkTimer); checkTimer = null; }
}