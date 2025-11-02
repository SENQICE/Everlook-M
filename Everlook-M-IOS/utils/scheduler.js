let sleepUntil = null;
let scheduleAt = null;
let schedulePlayMinutes = 0;
let uiTimer = null;
let toggleTimer = null;
let showSleep = true;

export function setSleep(minutes, updateLabel, onReached) {
  sleepUntil = minutes > 0 ? new Date(Date.now() + minutes*60000) : null;
  kickUi(updateLabel, onReached);
}

export function setSchedule(targetDate, playMinutes, updateLabel, onReached) {
  scheduleAt = targetDate instanceof Date ? targetDate : null;
  schedulePlayMinutes = playMinutes || 0;
  kickUi(updateLabel, onReached);
}

export function clearAll(updateLabel) {
  sleepUntil = null; scheduleAt = null; schedulePlayMinutes = 0;
  stopUi(); updateLabel && updateLabel('');
}

function kickUi(updateLabel, onReached) {
  stopUi();
  uiTimer = setInterval(() => {
    const now = new Date();
    let sleepText = '', schedText = '';

    if (sleepUntil) {
      const diff = sleepUntil - now;
      if (diff <= 0) {
        sleepUntil = null;
        onReached && onReached('sleep');
      } else {
        const m = Math.floor(diff/60000); const s = Math.floor((diff%60000)/1000);
        sleepText = `睡眠倒计时：${m.toString().padStart(2,'0')}:${s.toString().padStart(2,'0')}`;
      }
    }

    if (scheduleAt) {
      const diff = scheduleAt - now;
      if (diff <= 0) {
        const startedAt = scheduleAt;
        const payload = { startedAt, playMinutes: schedulePlayMinutes };
        scheduleAt = null;
        onReached && onReached('schedule', payload);
      } else {
        const m = Math.floor(diff/60000); const s = Math.floor((diff%60000)/1000);
        const hh = scheduleAt.getHours().toString().padStart(2,'0');
        const mm = scheduleAt.getMinutes().toString().padStart(2,'0');
        schedText = `预定 ${hh}:${mm} 倒计时：${m.toString().padStart(2,'0')}:${s.toString().padStart(2,'0')}`;
      }
    }

    const both = !!sleepText && !!schedText;
    if (both) {
      if (!toggleTimer) {
        toggleTimer = setInterval(()=>{ showSleep = !showSleep; }, 5000);
      }
      updateLabel && updateLabel(showSleep ? sleepText : schedText);
    } else {
      if (toggleTimer) { clearInterval(toggleTimer); toggleTimer = null; showSleep = true; }
      updateLabel && updateLabel(sleepText || schedText);
    }

    if (!sleepUntil && !scheduleAt) {
      stopUi(); updateLabel && updateLabel('');
    }
  }, 500);
}

function stopUi() {
  if (uiTimer) { clearInterval(uiTimer); uiTimer = null; }
  if (toggleTimer) { clearInterval(toggleTimer); toggleTimer = null; showSleep = true; }
}

export function getState() { return { sleepUntil, scheduleAt, schedulePlayMinutes }; }