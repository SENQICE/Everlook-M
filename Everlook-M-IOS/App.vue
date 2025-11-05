<script>
export default {
 onLaunch() {
 console.log('App Launch')
 },
 onShow() {
 console.log('App Show')
 },
 onHide() {
 console.log('App Hide')
 }
}
</script>

<style>
/* 全局样式 */
html, body, #app { height:100%; }
body { margin:0; background: #000; color: #fff; }
/*让非标准标签在H5下可见（fallback场景） */
view, text, image, slider { display:block; }
button { display:inline-block; }
</style>