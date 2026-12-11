<script setup>
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { api, setCurrentUser } from '../api'

const router = useRouter()
const form = ref({ userName: 'dispatcher', password: '123456' })
const loading = ref(false)

async function login() {
  loading.value = true
  try {
    const user = await api.login(form.value.userName, form.value.password)
    setCurrentUser(user)
    ElMessage.success(`欢迎回来，${user.displayName}`)
    router.push('/dashboard')
  } catch (e) {
    ElMessage.error(e.message)
  } finally { loading.value = false }
}

const accounts = [
  ['admin', '系统管理员'], ['dispatcher', '调度员'], ['customer', '货主客服'],
  ['carrier', '承运商'], ['driver', '司机'], ['finance', '财务']
]
</script>

<template>
  <div class="login tech-bg">
    <div class="left">
      <div class="logo"><div class="mark">T</div><span>TMS</span></div>
      <h1>全链路运输管理<br><span>智慧调度中心</span></h1>
      <p class="lead">订单 → 调度 → 提货 → 在途 → 签收 → 回单 → 结算<br>一屏掌控，异常闭环，费用可核。</p>
      <div class="features">
        <div><i class="dot" />履约可视 · 节点与轨迹实时同步</div>
        <div><i class="dot" />调度提效 · 规则推荐与人工确认</div>
        <div><i class="dot" />异常闭环 · 自动分级与超时升级</div>
        <div><i class="dot" />结算自动 · 规则计费与逐笔对账</div>
      </div>
      <div class="orbit"><div class="ring r1"/><div class="ring r2"/><div class="core"/></div>
      <div class="foot-note">ABP · Vue · Uniapp H5 &nbsp;|&nbsp; 地图合规：天地图</div>
    </div>

    <div class="right">
      <div class="login-card tech-card">
        <div class="card-head">
          <div class="eyebrow">SECURE ACCESS</div>
          <h2>登录工作台</h2>
          <p class="muted">请使用已配置的演示账号进入系统</p>
        </div>
        <el-form label-position="top" @keyup.enter="login">
          <el-form-item label="账号">
            <el-input v-model="form.userName" size="large" placeholder="请输入账号" clearable>
              <template #prefix><el-icon><User /></el-icon></template>
            </el-input>
          </el-form-item>
          <el-form-item label="密码">
            <el-input v-model="form.password" size="large" type="password" show-password placeholder="请输入密码">
              <template #prefix><el-icon><Lock /></el-icon></template>
            </el-input>
          </el-form-item>
          <el-button class="submit" type="primary" size="large" :loading="loading" @click="login">
            进入系统 <el-icon style="margin-left:6px"><Right /></el-icon>
          </el-button>
        </el-form>
        <div class="divider"><span>演示账号 · 密码均为 123456</span></div>
        <div class="accounts">
          <button v-for="[name, label] in accounts" :key="name" @click="form.userName = name">
            {{ label }} <span class="mono">{{ name }}</span>
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.login{display:flex;height:100vh;position:relative;z-index:1}
.left{position:relative;flex:1;padding:70px 8%;overflow:hidden;
  background:radial-gradient(800px 500px at 20% 20%,rgba(0,230,118,.12),transparent 70%)}
.logo{display:flex;align-items:center;gap:12px;font-size:22px;font-weight:800;letter-spacing:2px}
.mark{width:44px;height:44px;display:grid;place-items:center;border-radius:12px;background:linear-gradient(145deg,#00e676,#00894a);color:#04140c;font-size:24px;box-shadow:0 0 28px rgba(0,230,118,.4)}
h1{font-size:44px;line-height:1.25;margin:70px 0 18px;font-weight:750;letter-spacing:1px}
h1 span{background:linear-gradient(90deg,#00e676,#6bffb0);-webkit-background-clip:text;background-clip:text;color:transparent}
.lead{color:var(--tm-text-sub);line-height:1.9;font-size:15px}
.features{margin-top:38px;display:grid;gap:14px;color:var(--tm-text-sub);font-size:14px}
.features div{display:flex;align-items:center;gap:10px}.features .dot{color:var(--tm-primary)}
.foot-note{position:absolute;bottom:26px;color:var(--tm-text-muted);font-size:11px;letter-spacing:.4px}
.orbit{position:absolute;right:6%;bottom:8%;width:300px;height:300px;display:grid;place-items:center;opacity:.65}
.ring{position:absolute;border:1px solid rgba(0,230,118,.28);border-radius:50%}
.r1{inset:0;animation:spin 18s linear infinite}.r2{inset:46px;animation:spin 12s linear infinite reverse}
.ring::after{content:"";position:absolute;top:-3px;left:50%;width:6px;height:6px;border-radius:50%;background:var(--tm-primary);box-shadow:0 0 14px var(--tm-primary)}
.core{width:70px;height:70px;border-radius:50%;background:radial-gradient(circle,rgba(0,230,118,.5),transparent 70%);box-shadow:0 0 40px rgba(0,230,118,.3)}
@keyframes spin{to{transform:rotate(360deg)}}
.right{width:480px;flex:0 0 480px;display:grid;place-items:center;padding:30px;border-left:1px solid var(--tm-border);background:rgba(5,18,12,.62)}
.login-card{width:100%;max-width:390px;padding:34px}
.card-head{margin-bottom:26px}.eyebrow{font-size:10px;letter-spacing:2.5px;color:var(--tm-primary);margin-bottom:8px}
.card-head h2{font-size:24px;margin:0 0 6px;font-weight:700}.card-head p{font-size:12px;margin:0}
.submit{width:100%;height:44px;font-weight:650;letter-spacing:1px}
.divider{text-align:center;position:relative;margin:22px 0 14px;color:var(--tm-text-muted);font-size:11px}
.divider::before{content:"";position:absolute;top:50%;left:0;right:0;height:1px;background:var(--tm-border)}
.divider span{position:relative;background:var(--tm-panel-solid);padding:0 10px}
.accounts{display:grid;grid-template-columns:repeat(2,1fr);gap:8px}
.accounts button{cursor:pointer;background:rgba(0,230,118,.05);border:1px solid var(--tm-border);border-radius:8px;
  padding:8px;color:var(--tm-text-sub);font-size:12px;transition:.2s}
.accounts button:hover{border-color:var(--tm-primary);color:var(--tm-primary)}
.accounts .mono{color:var(--tm-text-muted);font-size:10px;margin-left:3px}
@media(max-width:1000px){.left{display:none}.right{width:100%;flex:1}}
</style>
