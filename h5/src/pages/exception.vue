<script setup>
import { ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import { api, queueAction } from '../common/api.js'
import '../common/theme.css'

const id = ref('')
const types = ['延误', '偏航', '货损', '拒收', '车辆故障']
const values = ['Delay', 'Deviation', 'CargoDamage', 'Rejection', 'VehicleFailure']
const typeIndex = ref(0)
const description = ref('')
const delayHours = ref(0)
const locationText = ref('')
const submitting = ref(false)
onLoad(options => { id.value = options.id })

async function submit() {
  if (!description.value) return uni.showToast({ title: '请填写异常描述', icon: 'none' })
  const data = {
    exceptionType: values[typeIndex.value], description: description.value,
    delayHours: Number(delayHours.value), locationText: locationText.value
  }
  const key = `ex-${id.value}-${Date.now()}`
  submitting.value = true
  try {
    await api.exception(id.value, data, key)
    uni.showToast({ title: '异常已上报', icon: 'success' })
    setTimeout(() => uni.navigateBack(), 900)
  } catch (e) {
    if (/网络|timeout|超时/i.test(e.message)) {
      queueAction({ path: `/execution/${id.value}/exception`, data, key })
      uni.showToast({ title: '已缓存，恢复网络后补传', icon: 'none' })
      setTimeout(() => uni.navigateBack(), 1200)
    } else uni.showToast({ title: e.message, icon: 'none' })
  } finally { submitting.value = false }
}
</script>

<template>
  <view class="page-bg">
    <view class="card">
      <view class="title">异常上报 · EXE-04</view>
      <view class="sub-title mt16">运单 <text class="mono green">{{ id }}</text></view>

      <label class="label">异常类型</label>
      <picker :range="types" @change="e => typeIndex = e.detail.value">
        <view class="picker">{{ types[typeIndex] }} ▾</view>
      </picker>

      <label class="label">描述（必填）</label>
      <textarea class="input" v-model="description" placeholder="发生了什么，当前影响是什么" style="height:160rpx" />

      <view class="grid mt16">
        <view><label class="label">延误小时</label><input class="input" v-model="delayHours" type="number" /></view>
        <view><label class="label">位置</label><input class="input" v-model="locationText" placeholder="如：G4 高速" /></view>
      </view>

      <view class="hint mt24">系统按类型与延误时长自动分级：P1 轻微 / P2 一般 / P3 严重；自动生成工单并指派责任人，超时自动升级。</view>
      <button class="btn danger" :disabled="submitting" @click="submit">{{ submitting ? '提交中…' : '提交异常' }}</button>
    </view>
  </view>
</template>
