<script setup>
import { ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import { api, queueAction } from '../common/api.js'
import '../common/theme.css'

const id = ref('')
const locationText = ref('')
const longitude = ref('')
const latitude = ref('')
const fileName = ref('pickup-proof.jpg')
const fileSize = ref(512000)
const submitting = ref(false)
onLoad(options => { id.value = options.id })

async function submit() {
  if (!locationText.value) return uni.showToast({ title: '请填写签到位置', icon: 'none' })
  const data = {
    nodeType: 'Pickup', occurTime: new Date().toISOString(), locationText: locationText.value,
    longitude: longitude.value ? Number(longitude.value) : null,
    latitude: latitude.value ? Number(latitude.value) : null,
    remark: '司机端提货签到'
  }
  submitting.value = true
  try {
    await api.pickup(id.value, data, `pickup-${id.value}-${Date.now()}`)
    uni.showToast({ title: '签到成功', icon: 'success' })
    setTimeout(() => uni.navigateBack(), 900)
  } catch (e) {
    if (/网络|timeout|超时/i.test(e.message)) {
      queueAction({ path: `/execution/${id.value}/pickup`, data, key: `pickup-${id.value}-${Date.now()}` })
      uni.showToast({ title: '已本地缓存，恢复网络后补传', icon: 'none' })
      setTimeout(() => uni.navigateBack(), 1200)
    } else uni.showToast({ title: e.message, icon: 'none' })
  } finally { submitting.value = false }
}
</script>

<template>
  <view class="page-bg">
    <view class="card">
      <view class="title">提货签到 · EXE-01</view>
      <view class="sub-title mt16">运单 <text class="mono green">{{ id }}</text></view>

      <label class="label">签到时间</label>
      <view class="picker">{{ new Date().toLocaleString('zh-CN', { hour12: false }) }}</view>

      <label class="label">位置（必填）</label>
      <input class="input" v-model="locationText" placeholder="如：广州市天河区仓库门口" />

      <view class="grid mt16">
        <view><label class="label">经度</label><input class="input" v-model="longitude" placeholder="可选" /></view>
        <view><label class="label">纬度</label><input class="input" v-model="latitude" placeholder="可选" /></view>
      </view>

      <view class="map-box mt24">
        <view class="map-grid"></view>
        <view class="map-text"><view class="green" style="font-size:48rpx">◎</view><view class="sub-title mt16">天地图定位</view><view class="muted">Key 服务端代理 · 浏览器能力降级</view></view>
      </view>

      <label class="label">装货凭证文件名</label>
      <input class="input" v-model="fileName" placeholder="pickup-proof.jpg" />
      <view class="hint mt16">附件规范：JPG / PNG / PDF，单文件 ≤10 MB，单运单 ≤10 个。</view>

      <button class="btn" :disabled="submitting" @click="submit">{{ submitting ? '提交中…' : '确认签到' }}</button>
    </view>
  </view>
</template>
