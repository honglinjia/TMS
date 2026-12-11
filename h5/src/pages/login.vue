<script setup>
import { ref } from 'vue'
import { api, setCurrentUser } from '../common/api.js'
import '../common/theme.css'

const userName = ref('driver')
const password = ref('123456')
const loading = ref(false)
const err = ref('')

async function login() {
  err.value = ''
  loading.value = true
  try {
    const user = await api.login(userName.value, password.value)
    setCurrentUser(user)
    uni.reLaunch({ url: '/pages/tasks' })
  } catch (e) { err.value = e.message }
  finally { loading.value = false }
}
</script>

<template>
  <view class="page-bg login">
    <view class="hero">
      <view class="mark">T</view>
      <view class="title">TMS 司机端</view>
      <view class="sub-title">全链路运输 · 移动执行</view>
    </view>

    <view class="card">
      <view class="title">登录工作台</view>
      <view class="sub-title" style="margin-top:10rpx">使用账号进入司机任务中心</view>

      <label class="label">账号</label>
      <input class="input" v-model="userName" placeholder="请输入账号" />
      <label class="label">密码</label>
      <input class="input" v-model="password" password placeholder="请输入密码" />

      <view v-if="err" class="err">{{ err }}</view>
      <button class="btn" :disabled="loading" @click="login">{{ loading ? '登录中…' : '进入任务中心' }}</button>
      <view class="hint mt24">演示账号：driver / 123456（司机）；carrier / 123456（承运商轻量访问）。本端为 uni-app H5。</view>
    </view>

    <view class="foot">地图服务：天地图 · Key 服务端代理 · 前端仅占位</view>
  </view>
</template>

<style scoped>
.login { padding: 100rpx 32rpx 40rpx; }
.hero { margin-bottom: 56rpx; }
.mark { width: 88rpx; height: 88rpx; border-radius: 22rpx; display: flex; align-items: center; justify-content: center;
  background: linear-gradient(145deg,#00e676,#00894a); color: #04140c; font-size: 48rpx; font-weight: 800;
  box-shadow: 0 0 40rpx rgba(0,230,118,.35); margin-bottom: 28rpx; }
.sub-title { margin-top: 8rpx; }
.err { margin-top: 20rpx; color: #ff5d6c; font-size: 22rpx; }
.foot { text-align: center; color: var(--tm-text-muted); font-size: 20rpx; margin-top: 40rpx; }
</style>
