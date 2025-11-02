<template>
  <view class="page">
    <image :src="current.img" class="top"
      @touchstart="touchStart" @touchend="touchEnd" />

    <view class="center">
      <button class="btn" @click="togglePlay">{{ playing ? '停止' : '播放' }}</button>
    </view>

    <view class="bottom">
      <text class="status">{{ status }}</text>
      <text class="count">{{ countText }}</text>
      <slider min="0" max="1" step="0.01" :value="volume" @change="onVolume" />

      <view class="row">
        <button class="btn small" @click="sleepAction">睡眠计时</button>
        <button class="btn small" @click="scheduleAction">预定模式</button>
        <button class="btn small warn" @click="cancelSchedule">取消预定</button>
      </view>
    </view>
  </view>
</template>

<script setup>
import { ref, computed, onMounted, onUnmounted } from 'vue'
import { stations } from '@/utils/stations.js'
import { getAudio, startProgressCheck, stopProgressCheck } from '@/utils/audio.js'
import { setSleep, setSchedule, clearAll, getState } from '@/utils/scheduler.js'

const idx = ref(0)
const current = computed(()=> stations[idx.value])
const playing = ref(false)
const status = ref('准备就绪')
const countText = ref('')
const volume = ref(1.0)

let touchX = 0
function touchStart(e){ touchX = e.changedTouches?.[0]?.pageX || 0 }
function touchEnd(e){
  const dx = (e.changedTouches?.[0]?.pageX || 0) - touchX
  if (dx < -40) idx.value = (idx.value + 1) % stations.length
  else if (dx > 40) idx.value = (idx.value - 1 + stations.length) % stations.length
  if (playing.value) playStream()
}

function playStream(){
  const a = getAudio()
  a.src = current.value.url
  a.volume = volume.value
  a.play()
  status.value = '正在播放'
  playing.value = true
  startProgressCheck(()=>{ status.value = '检测到卡死，自动重连...' })
}
function stopStream(){
  const a = getAudio()
  a.stop()
  stopProgressCheck()
  playing.value = false
  status.value = '已停止'
}
function togglePlay(){
  if (playing.value) stopStream()
  else playStream()
}
function onVolume(e){
  volume.value = Number(e.detail.value)
  getAudio().volume = volume.value
}

async function sleepAction(){
  const sheet = await uni.showActionSheet({
    itemList:['10分钟','20分钟','30分钟','1小时','自定义','取消睡眠']
  }).catch(()=>null)
  if (!sheet) return
  const pick = ['10分钟','20分钟','30分钟','1小时','自定义','取消睡眠'][sheet.tapIndex]
  if (!pick || pick==='取消睡眠') {
    // 仅取消睡眠，保留预定
    const st = getState()
    setSleep(0, t => countText.value = t, onReached)
    if (!st.scheduleAt) countText.value = ''
    status.value='已取消睡眠'
    return
  }
  let mins = 0
  if (pick==='10分钟') mins = 10
  else if (pick==='20分钟') mins = 20
  else if (pick==='30分钟') mins = 30
  else if (pick==='1小时') mins = 60
  else {
    const input = await uni.showModal({ title:'自定义', editable:true, placeholderText:'输入分钟数' })
    if (input.confirm) mins = parseInt(input.content||'0')||0
  }
  setSleep(mins, t => countText.value = t, onReached)
  status.value='已设置睡眠'
}

async function scheduleAction(){
  const now = new Date()
  const hour = await uni.showModal({ title:'预定模式', editable:true, placeholderText:'小时(0-23)', content:String(now.getHours()) })
  if (!hour.confirm) return
  const minute = await uni.showModal({ title:'预定模式', editable:true, placeholderText:'分钟(0-59)', content:String(now.getMinutes()) })
  if (!minute.confirm) return
  const dur = await uni.showModal({ title:'预定模式', editable:true, placeholderText:'播放时长(分钟，0不限)', content:'0' })
  if (!dur.confirm) return

  const h = Math.min(23, Math.max(0, parseInt(hour.content||'0')||0))
  const m = Math.min(59, Math.max(0, parseInt(minute.content||'0')||0))
  const d = Math.max(0, parseInt(dur.content||'0')||0)

  const target = new Date()
  target.setHours(h); target.setMinutes(m); target.setSeconds(0); target.setMilliseconds(0)
  if (target <= new Date()) target.setDate(target.getDate()+1)

  setSchedule(target, d, t => countText.value = t, (type, payload)=>{
    if (type==='schedule'){
      if (!playing.value) playStream()
      if (payload?.playMinutes > 0){
        setSleep(payload.playMinutes, t => countText.value = t, onReached)
        status.value = `预定到时，已启动睡眠${payload.playMinutes}分钟`
      } else {
        status.value = `预定到时，正在播放`
      }
    }
  })
  const hh = target.getHours().toString().padStart(2,'0')
  const mm = target.getMinutes().toString().padStart(2,'0')
  status.value = `已预定：${hh}:${mm}`
}

function cancelSchedule(){
  const st = getState()
  if (!st.scheduleAt) { uni.showToast({title:'无预定', icon:'none'}); return }
  setSchedule(null, 0, t => countText.value = t)
  status.value = '已取消预定'
  // 若也无睡眠，则清空label
  const st2 = getState()
  if (!st2.sleepUntil) countText.value = ''
}

// 来自 scheduler 的到点回调
function onReached(type){
  if (type==='sleep' && playing.value){
    stopStream()
    status.value = '睡眠暂停'
  }
}

onMounted(()=>{ status.value='准备就绪' })
onUnmounted(()=>{ stopProgressCheck(); clearAll(t => {}) })
</script>

<style>
.page { display:flex; flex-direction:column; height:100vh; background:#000; color:#fff }
.top { width:100%; height:180rpx; margin-top:24rpx; object-fit:contain }
.center { flex:1; align-items:center; justify-content:center; display:flex }
.btn { background:#222; color:#fff; border-radius:16rpx; padding:12rpx 20rpx }
.small { margin:0 8rpx; font-size:24rpx }
.warn { background:#444 }
.bottom { padding:24rpx }
.status, .count { display:block; text-align:center; opacity:.85; margin:8rpx 0 }
.row { display:flex; gap:16rpx; justify-content:center; margin-top:8rpx }
</style>