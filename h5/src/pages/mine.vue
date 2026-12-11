<script setup>
import { ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import { api, currentUser, setCurrentUser, queueSize, flushQueue } from '../common/api.js'
import '../common/theme.css'

const user = ref(currentUser())
const pending = ref(0)
const map = ref(null)
const roleText = { Driver: '司机', Carrier: '承运商管理员', Customer: '货主客服', Dispatcher: '调度员', Admin: '管理员', Finance: '财务' }
onShow(async () => {
  pending.value = queueSize()
  try { map.value = await api.mapConfig() } catch (e) { /* 忽略 */ }
})

async function sync() {
  const r = await flushQueue()
  pending.value = queueSize()
  uni.showToast({ title: `补传 ${r.ok} 条，剩余 ${r.remain} 条`, icon: 'none' })
}
function logout() {
  uni.showModal({
    title: '退出登录', content: '确认退出当前账号？',
    success: res => { if (res.confirm) { setCurrentUser(null); uni.reLaunch({ url: '/pages/login' }) } }
  })
}
</script>

<template>
  <view class="page-bg">
    <view class="card profile">
      <view class="avatar">{{ (user?.displayName || '用').slice(0,1) }}</view>
      <view>
        <view class="title">{{ user?.displayName || '未登录' }}</view>
        <view class="sub-title mt16">{{ roleText[user?.role] || user?.role }} · {{ user?.userName }}</view>
      </view>
    </view>

    <view class="card">
      <view class="between" @click="sync">
        <view><view class="title" style="font-size:28rpx">离线缓存队列</view><view class="muted mt16">弱网补传 · EXE-02</view></view>
        <view class="row"><text class="sync-num" :class="pending>0?'has':''">{{ pending }}</text><text class="green">补传 →</text></view>
      </view>
    </view>

    <view class="card">
      <view class="title" style="font-size:30rpx">端侧信息</view>
      <view class="info"><text>开发框架</text><text class="green">Uniapp（H5 平台）</text></view>
      <view class="info"><text>地图服务</text><text class="green">天地图（合规）</text></view>
      <view class="info"><text>Key 状态</text><text :class="map?.configured ? 'green' : 'muted'">{{ map?.configured ? '服务端已配置' : '前端占位' }}</text></view>
      <view class="info"><text>绑定车辆</text><text class="mono">{{ user?.vehicleId ? String(user.vehicleId).slice(0,8) : '未绑定' }}</text></view>
      <view class="hint mt24">H5 能力降级：持续后台定位、高精度定位与离线补传依赖浏览器/WebView 标准能力，按 PRD 降级方案处理。</view>
    </view>

    <button class="btn danger" @click="logout">退出登录</button>
    <view class="foot">TMS 司机端 · PRD V1.4 · ABP / Vue / Uniapp</view>

    <view class="bottom">
      <view class="bottom-item" @click="uni.navigateTo({url:'/pages/tasks'})">任务</view>
      <view class="bottom-item active"><text class="dot"></text>我的</view>
    </view>
  </view>
</template>

<style scoped>
.profile { display: flex; align-items: center; gap: 24rpx; }
.avatar { width: 100rpx; height: 100rpx; border-radius: 24rpx; display: flex; align-items: center; justify-content: center;
  background: linear-gradient(145deg,#00e676,#00894a); color:#04140c; font-size:44rpx; font-weight:800; }
.sync-num { font-size: 40rpx; font-weight: 700; color: var(--tm-text-muted); margin-right: 16rpx; }
.sync-num.has { color: var(--tm-primary); }
.info { display: flex; justify-content: space-between; padding: 18rpx 0; border-bottom: 1rpx dashed var(--tm-border); font-size: 26rpx; }
.info text:first-child { color: var(--tm-text-muted); }
.foot { text-align: center; color: var(--tm-text-muted); font-size: 20rpx; margin-top: 36rpx; padding-bottom: 120rpx; }
.bottom { position: fixed; left:0; right:0; bottom:0; height:110rpx; display:flex; background:rgba(7,22,16,.96); border-top:1rpx solid var(--tm-border); }
.bottom-item { flex:1; display:flex; align-items:center; justify-content:center; gap:10rpx; color:var(--tm-text-muted); font-size:26rpx; }
.bottom-item.active { color: var(--tm-primary); }
</style>
