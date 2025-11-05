import { createSSRApp } from 'vue'
import App from './App.vue'
import './uni.scss'
import './uni.promisify.adaptor.js'

export function createApp() {
 const app = createSSRApp(App)
 return { app }
}

// 强化 H5 回退：若1.5s 内未渲染任何页面，则直接挂载首页，避免黑屏
(function(){
 if (typeof window === 'undefined') return
 const fallbackMount = () => {
 import('./pages/index/index.vue').then(mod => {
 const Root = mod.default
 const app = createSSRApp(Root)
 app.mount('#app')
 console.warn('[everlook] fallback mounted pages/index')
 }).catch(err => {
 console.error('[everlook] fallback mount failed', err)
 const el = document.getElementById('app')
 if (el) el.innerHTML = '<div style="color:#fff;padding:16px">加载失败：'+ String(err) +'</div>'
 })
 }
 const tryFallback = () => {
 const el = document.getElementById('app')
 if (!el) return
 const hasContent = el.childElementCount >0 || (el.textContent && el.textContent.trim().length >0)
 if (!hasContent) fallbackMount()
 }
 // 如果 uni运行时未注入，直接回退
 if (!window.__uniConfig) {
 document.addEventListener('DOMContentLoaded', () => setTimeout(tryFallback,1200))
 } else {
 // 即使有 uni运行时，也做超时兜底
 document.addEventListener('DOMContentLoaded', () => setTimeout(tryFallback,1500))
 }
})();