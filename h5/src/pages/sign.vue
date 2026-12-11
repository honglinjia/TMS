<script setup>
import { ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import { api, queueAction } from '../common/api.js'
import '../common/theme.css'

const id = ref('')
const signer = ref('')
const podFile = ref('pod-001.jpg')
const podPath = ref('oss://tms/pod-001.jpg')
const busy = ref(false)
const signed = ref(false)
onLoad(options => { id.value = options.id })

async function doSign() {
  if (!signer.value) return uni.showToast({ title: '请填写签收人', icon: 'none' })
  busy.value = true
  try {
    await api.sign(id.value, { signer: signer.value, signTime: new Date().toISOString(), remark: '司机端签收' })
    signed.value = true
    uni.showToast({ title: '签收成功', icon: 'success' })
  } catch (e) {
    if (/网络/i.test(e.message)) {
      queueAction({ path: `/execution/${id.value}/sign`, data: { signer: signer.value, signTime: new Date().toISOString() }, key: `sign-${id.value}-${Date.now()}` })
      signed.value = true
      uni.showToast({ title: '已缓存签收，恢复网络后补传', icon: 'none' })
    } else uni.showToast({ title: e.message, icon: 'none' })
  } finally { busy.value = false }
}

async function doPod() {
  if (!podFile.value) return uni.showToast({ title: '请填写回单文件名', icon: 'none' })
  busy.value = true
  try {
    await api.pod(id.value, { fileName: podFile.value, contentType: 'image/jpeg', size: 512000, storagePath: podPath.value }, `pod-${id.value}-${Date.now()}`)
    uni.showToast({ title: '回单上传成功', icon: 'success' })
    setTimeout(() => uni.navigateBack(), 900)
  } catch (e) {
    if (/网络/i.test(e.message)) {
      queueAction({ path: `/execution/${id.value}/pod`, data: { fileName: podFile.value, contentType: 'image/jpeg', size: 512000, storagePath: podPath.value }, key: `pod-${id.value}-${Date.now()}` })
      uni.showToast({ title: '已缓存回单，恢复网络后补传', icon: 'none' })
    } else uni.showToast({ title: e.message, icon: 'none' })
  } finally { busy.value = false }
}
</script>

<template>
  <view class="page-bg">
    <view class="card">
      <view class="title">签收与回单 · EXE-03</view>
      <view class="sub-title mt16">运单 <text class="mono green">{{ id }}</text></view>

      <label class="label">签收人（必填）</label>
      <input class="input" v-model="signer" placeholder="收货方签收人姓名" />
      <label class="label">签收时间</label>
      <view class="picker">{{ new Date().toLocaleString('zh-CN', { hour12: false }) }}</view>
      <button class="btn" :disabled="busy || signed" @click="doSign">{{ signed ? '已签收' : '确认签收' }}</button>
    </view>

    <view class="card">
      <view class="title" style="font-size:30rpx">上传回单</view>
      <label class="label">回单文件名</label>
      <input class="input" v-model="podFile" placeholder="pod-001.jpg" />
      <label class="label">存储路径</label>
      <input class="input" v-model="podPath" placeholder="附件服务返回路径" />
      <view class="hint mt16">回单照片必传；上传后运单进入“已回单”。</view>
      <button class="btn ghost" :disabled="busy" @click="doPod">上传回单</button>
    </view>
  </view>
</template>
