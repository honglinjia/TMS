<script setup>
import { ref } from 'vue'
import { onShow, onPullDownRefresh } from '@dcloudio/uni-app'
import { api, currentUser, queueSize, flushQueue } from '../common/api.js'
import '../common/theme.css'

const tasks = ref([])
const loading = ref(false)
const pending = ref(0)
const err = ref('')
const statusText = { Dispatched: '已派车', PickedUp: '已提货', InTransit: '运输中', Signed: '已签收', PodReceived: '已回单', Exception: '异常中' }

async function load() {
  loading.value = true
  err.value = ''
  try {
    tasks.value = await api.tasks()
    pending.value = queueSize()
  } catch (e) { err.value = e.message }
  finally { loading.value = false; uni.stopPullDownRefresh() }
}
onShow(load)
onPullDownRefresh(load)

async function sync() {
  const r = await flushQueue()
  uni.showToast({ title: `补传成功 ${r.ok} 条，剩余 ${r.remain} 条`, icon: 'none' })
  load()
}

function openTask(t) {
  uni.showActionSheet({
    itemList: ['提货签到', '在途节点上报', '异常上报', '签收与回单', '查看轨迹提示'],
    success: res => {
      const id = t.id || t.Id
      const routes = ['pickup', 'node', 'exception', 'sign']
      if (res.tapIndex === 4) {
        uni.showModal({ title: '轨迹地图', content: '轨迹在天地图底图回放（Key 服务端代理，前端仅占位）。', showCancel: false })
        return
      }
      uni.navigateTo({ url: `/pages/${routes[res.tapIndex]}?id=${id}` })
    }
  })
}
function goMine() { uni.navigateTo({ url: '/pages/mine' }) }
</script>

<template>
  <view class="page-bg">
    <view class="head">
      <view>
        <view class="title">我的任务</view>
        <view class="sub-title">{{ currentUser()?.displayName || '司机' }} · 共 {{ tasks.length }} 项待执行</view>
      </view>
      <view class="tag green"><text class="dot"></text>在线</view>
    </view>

    <view class="card sync-card">
      <view class="between">
        <view>
          <view class="title" style="font-size:28rpx">离线补传队列</view>
          <view class="muted mt16">弱网时本地缓存，恢复网络后补传 · EXE-02</view>
        </view>
        <view class="sync-num" :class="pending > 0 ? 'has' : ''">{{ pending }}</view>
      </view>
      <button class="btn ghost" @click="sync">立即补传</button>
    </view>

    <view v-if="err" class="err card">{{ err }} <text class="green" @click="load">点击重试</text></view>

    <view v-for="t in tasks" :key="t.id || t.Id" class="card task" @click="openTask(t)">
      <view class="between">
        <text class="mono green" style="font-size:26rpx">{{ t.waybillNo || t.WaybillNo }}</text>
        <text class="tag" :class="(t.status || t.Status) === 'Exception' ? 'danger' : 'green'">
          <text class="dot"></text>{{ statusText[t.status || t.Status] || t.status }}
        </text>
      </view>
      <view class="route">{{ t.route || t.Route }}</view>
      <view class="between mt16">
        <text class="muted">计划到达 {{ new Date(t.plannedArrivalTime || t.PlannedArrivalTime).toLocaleString('zh-CN', { hour12: false }) }}</text>
        <text class="green">执行任务 →</text>
      </view>
    </view>

    <view v-if="!tasks.length && !loading" class="empty">暂无待执行任务</view>

    <view class="bottom">
      <view class="bottom-item active"><text class="dot"></text>任务</view>
      <view class="bottom-item" @click="goMine">我的</view>
    </view>
  </view>
</template>

<style scoped>
.head { display: flex; justify-content: space-between; align-items: flex-start; padding: 12rpx 6rpx 28rpx; }
.sync-card { padding: 24rpx 28rpx; }
.sync-num { font-size: 48rpx; font-weight: 700; color: var(--tm-text-muted); }
.sync-num.has { color: var(--tm-primary); text-shadow: 0 0 20rpx rgba(0,230,118,.4); }
.task:active { transform: scale(.99); opacity: .9; }
.route { font-size: 32rpx; font-weight: 600; margin-top: 18rpx; }
.err { color: #ff5d6c; font-size: 24rpx; }
.empty { text-align: center; color: var(--tm-text-muted); padding: 80rpx 0; }
.bottom { position: fixed; left: 0; right: 0; bottom: 0; height: 110rpx; display: flex;
  background: rgba(7,22,16,.96); border-top: 1rpx solid var(--tm-border); }
.bottom-item { flex: 1; display: flex; align-items: center; justify-content: center; gap: 10rpx; color: var(--tm-text-muted); font-size: 26rpx; }
.bottom-item.active { color: var(--tm-primary); }
</style>
