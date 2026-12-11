<script setup>
import { ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import { api, currentUser } from '../common/api.js'
import '../common/theme.css'

const user = ref(currentUser())
const orders = ref([])
const detail = ref(null)
const track = ref(null)
const fees = ref(null)
const loading = ref(false)

async function load() {
  loading.value = true
  try { orders.value = await api.portalOrders({}) || [] }
  catch (e) { uni.showToast({ title: e.message, icon: 'none' }) }
  finally { loading.value = false }
}
onShow(load)

async function open(row) {
  try {
    detail.value = await api.portalOrderDetail(row.id)
    track.value = null; fees.value = null
  } catch (e) { uni.showToast({ title: e.message, icon: 'none' }) }
}

async function showTrack() {
  const wb = detail.value?.waybills?.[0]
  if (!wb) return uni.showToast({ title: '该订单暂无运单', icon: 'none' })
  try { track.value = await api.portalTrack(wb.id) }
  catch (e) { uni.showToast({ title: e.message, icon: 'none' }) }
}

async function showFees() {
  const wb = detail.value?.waybills?.[0]
  if (!wb) return uni.showToast({ title: '该订单暂无运单', icon: 'none' })
  try { fees.value = await api.portalFees(wb.id) }
  catch (e) { uni.showToast({ title: e.message, icon: 'none' }) }
}
</script>

<template>
  <view class="page-bg">
    <view class="card head">
      <view class="title">客户门户 · POR-01~04</view>
      <view class="muted mt16">当前账号：{{ user?.displayName }}（{{ user?.userName }}）｜仅展示本人订单</view>
    </view>

    <view v-if="loading" class="card muted">加载中…</view>
    <view v-for="o in orders" :key="o.id" class="card order" @click="open(o)">
      <view class="between">
        <view class="title mono" style="font-size:28rpx">{{ o.orderNo }}</view>
        <view class="status">{{ o.status }}</view>
      </view>
      <view class="muted mt16">{{ o.goodsName }} · {{ o.route }}</view>
      <view class="muted mt8">{{ o.creationTime }}</view>
    </view>
    <view v-if="!loading && !orders.length" class="card muted">暂无本人订单，可在 Web 客户门户自助下单</view>

    <view v-if="detail" class="card">
      <view class="title">订单详情 · {{ detail.order?.orderNo }}</view>
      <view class="info"><text>货物</text><text>{{ detail.order?.goodsName }} / {{ detail.order?.weight }}t</text></view>
      <view class="info"><text>状态</text><text class="green">{{ detail.order?.status }}</text></view>
      <view class="info"><text>运单</text><text>{{ detail.waybills?.length || 0 }} 张</text></view>
      <view class="btn-row">
        <button class="btn ghost" @click="showTrack">轨迹</button>
        <button class="btn ghost" @click="showFees">对账</button>
      </view>
      <view v-if="track" class="mt24">
        <view class="title" style="font-size:28rpx">节点轨迹（{{ track.count }}）</view>
        <view v-for="(n,i) in track.nodes" :key="i" class="node">
          <text class="mono">{{ n.time }}</text> · {{ n.node }} · {{ n.location || n.Node || '' }}
        </view>
      </view>
      <view v-if="fees" class="mt24">
        <view class="title" style="font-size:28rpx">费用与对账 · {{ fees.waybillNo }}</view>
        <view class="info"><text>费用总额(含税9%)</text><text class="green">¥{{ fees.feeTotal }}</text></view>
        <view class="info"><text>对账单</text><text>{{ fees.statementNo || '暂无' }}</text></view>
        <view class="info"><text>状态</text><text>{{ fees.statementStatus || '—' }}</text></view>
      </view>
    </view>

    <view class="foot">TMS 客户门户 · PRD V2.0 · ABP / Vue / Uniapp H5</view>
    <view class="bottom">
      <view class="bottom-item" @click="uni.reLaunch({url:'/pages/tasks'})">任务</view>
      <view class="bottom-item active"><text class="dot"></text>客户门户</view>
      <view class="bottom-item" @click="uni.reLaunch({url:'/pages/mine'})">我的</view>
    </view>
  </view>
</template>

<style scoped>
.head .title { color: var(--tm-primary); font-size: 32rpx; }
.order { margin-bottom: 16rpx; }
.status { color: var(--tm-primary); background: rgba(0,230,118,.1); padding: 4rpx 18rpx; border-radius: 16rpx; font-size: 24rpx; }
.info { display:flex; justify-content:space-between; padding:16rpx 0; border-bottom:1rpx dashed var(--tm-border); font-size:26rpx; }
.info text:first-child { color:var(--tm-text-muted); }
.btn-row { display:flex; gap:16rpx; margin-top:20rpx; }
.btn { flex:1; font-size:26rpx; margin:0; }
.node { font-size:24rpx; color:var(--tm-text-sub); padding:10rpx 0; border-left:2rpx solid var(--tm-primary); padding-left:16rpx; margin-left:6rpx; }
.foot { text-align:center; color:var(--tm-text-muted); font-size:20rpx; margin-top:30rpx; padding-bottom:120rpx; }
.bottom { position:fixed; left:0; right:0; bottom:0; height:110rpx; display:flex; background:rgba(7,22,16,.96); border-top:1rpx solid var(--tm-border); }
.bottom-item { flex:1; display:flex; align-items:center; justify-content:center; gap:10rpx; color:var(--tm-text-muted); font-size:26rpx; }
.bottom-item.active { color:var(--tm-primary); }
</style>
