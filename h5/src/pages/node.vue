<script setup>
import { ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import { api, queueAction } from '../common/api.js'
import '../common/theme.css'

const id = ref('')
const types = ['出发', '中转', '到达', '签收']
const values = ['Departure', 'Transit', 'Arrival', 'Signed']
const typeIndex = ref(0)
const locationText = ref('')
const remark = ref('')
const makeup = ref(false)
const idempotencyKey = ref('')
const submitting = ref(false)
onLoad(options => { id.value = options.id; idempotencyKey.value = `node-${options.id}-${Date.now()}` })

async function submit() {
  if (!locationText.value) return uni.showToast({ title: '请填写位置', icon: 'none' })
  const data = {
    nodeType: values[typeIndex.value], occurTime: new Date().toISOString(),
    locationText: locationText.value, remark: remark.value, isMakeup: makeup.value
  }
  submitting.value = true
  try {
    await api.node(id.value, data, idempotencyKey.value)
    uni.showToast({ title: '节点上报成功', icon: 'success' })
    setTimeout(() => uni.navigateBack(), 900)
  } catch (e) {
    if (/网络|timeout|超时/i.test(e.message)) {
      queueAction({ path: `/execution/${id.value}/node`, data, key: idempotencyKey.value })
      uni.showToast({ title: '已缓存，恢复网络后补传', icon: 'none' })
      setTimeout(() => uni.navigateBack(), 1200)
    } else uni.showToast({ title: e.message, icon: 'none' })
  } finally { submitting.value = false }
}
</script>

<template>
  <view class="page-bg">
    <view class="card">
      <view class="title">在途节点上报 · EXE-02</view>
      <view class="sub-title mt16">运单 <text class="mono green">{{ id }}</text></view>

      <label class="label">节点类型</label>
      <picker :range="types" @change="e => typeIndex = e.detail.value">
        <view class="picker">{{ types[typeIndex] }} ▾</view>
      </picker>

      <label class="label">上报时间</label>
      <view class="picker">{{ new Date().toLocaleString('zh-CN', { hour12: false }) }}</view>

      <label class="label">位置</label>
      <input class="input" v-model="locationText" placeholder="如：高速服务区" />

      <label class="label">备注</label>
      <input class="input" v-model="remark" placeholder="可选" />

      <label class="label">幂等键（补传去重）</label>
      <input class="input" v-model="idempotencyKey" />

      <view class="row mt24" @click="makeup = !makeup">
        <view :class="makeup ? 'tag green' : 'tag'"><text v-if="makeup">✓ </text>离线补传</view>
      </view>

      <view class="hint mt16">节点须按顺序上报，时间不得早于上一节点；重复提交同一幂等键只生效一次。</view>
      <button class="btn" :disabled="submitting" @click="submit">{{ submitting ? '提交中…' : '上报节点' }}</button>
    </view>
  </view>
</template>
