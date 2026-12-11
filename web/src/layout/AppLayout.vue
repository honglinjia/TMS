<script setup>
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { ElMessageBox } from 'element-plus'
import { currentUser, setCurrentUser } from '../api'

const router = useRouter()
const route = useRoute()
const user = ref(currentUser())
const now = ref(new Date())
let timer

const menus = computed(() => route.parent?.matched?.[0]?.children || router.getRoutes().find(r => r.path === '/')?.children || [])
const title = computed(() => route.meta.title || '运营总览')
const roleLabel = computed(() => ({ Admin: '系统管理员', Dispatcher: '调度员', Customer: '货主客服', Carrier: '承运商', Driver: '司机', Finance: '财务' }[user.value?.role] || '未知角色'))

const accounts = [
  { userName: 'admin', role: 'Admin', displayName: '系统管理员' },
  { userName: 'dispatcher', role: 'Dispatcher', displayName: '调度员' },
  { userName: 'customer', role: 'Customer', displayName: '货主客服' },
  { userName: 'carrier', role: 'Carrier', displayName: '承运商管理员' },
  { userName: 'driver', role: 'Driver', displayName: '司机' },
  { userName: 'finance', role: 'Finance', displayName: '财务人员' }
]
function switchAccount(name) {
  if (name === 'logout') return logout()
  const a = accounts.find(x => x.userName === name)
  setCurrentUser(a)
  user.value = a
  location.reload()
}
async function logout() {
  await ElMessageBox.confirm('确认退出当前账号？', '提示', { type: 'warning' })
  setCurrentUser(null)
  router.push('/login')
}
const fmt = d => d.toLocaleString('zh-CN', { hour12: false })
onMounted(() => { timer = setInterval(() => now.value = new Date(), 1000) })
onUnmounted(() => clearInterval(timer))
</script>

<template>
  <div class="shell tech-bg">
    <aside class="sidebar">
      <div class="brand">
        <div class="brand-mark"><span>T</span></div>
        <div>
          <div class="brand-name">TMS <span>运输管理</span></div>
          <div class="brand-sub">SMART LOGISTICS PLATFORM</div>
        </div>
      </div>

      <div class="side-section">工作台</div>
      <nav class="nav">
        <router-link v-for="m in router.getRoutes().find(r => r.path === '/').children.filter(c => ['dashboard','orders','dispatch','execution','finance'].includes(c.path))"
                     :key="m.path" :to="'/'+m.path" class="nav-item">
          <el-icon><component :is="m.meta.icon" /></el-icon>
          <span>{{ m.meta.title }}</span>
          <i class="nav-line" />
        </router-link>
      </nav>
      <div class="side-section">分析与集成</div>
      <nav class="nav">
        <router-link v-for="m in router.getRoutes().find(r => r.path === '/').children.filter(c => ['reports','track','integration','enhance','performance','portal','scheduling','invoices'].includes(c.path))"
                     :key="m.path" :to="'/'+m.path" class="nav-item">
          <el-icon><component :is="m.meta.icon" /></el-icon>
          <span>{{ m.meta.title }}</span>
          <i class="nav-line" />
        </router-link>
      </nav>
      <div class="side-section">配置</div>
      <nav class="nav">
        <router-link v-for="m in router.getRoutes().find(r => r.path === '/').children.filter(c => ['master','system'].includes(c.path))"
                     :key="m.path" :to="'/'+m.path" class="nav-item">
          <el-icon><component :is="m.meta.icon" /></el-icon>
          <span>{{ m.meta.title }}</span>
          <i class="nav-line" />
        </router-link>
      </nav>

      <div class="side-foot">
        <div class="map-chip"><span class="dot green pulse" /> 地图服务：天地图（合规）</div>
        <div class="version">ABP · Vue · Uniapp H5 &nbsp;|&nbsp; PRD V2.0</div>
      </div>
    </aside>

    <div class="main">
      <header class="topbar">
        <div class="crumb">
          <span class="muted">TMS /</span> <b>{{ title }}</b>
          <span class="tag green" style="margin-left:12px"><i class="dot pulse" /> 系统运行中</span>
        </div>
        <div class="top-actions">
          <span class="clock mono">{{ fmt(now) }}</span>
          <el-dropdown trigger="click" @command="switchAccount">
            <button class="user-chip">
              <span class="avatar">{{ (user?.displayName || '用').slice(0,1) }}</span>
              <span>{{ user?.displayName }}</span>
              <span class="tag">{{ roleLabel }}</span>
              <el-icon><ArrowDown /></el-icon>
            </button>
            <template #dropdown>
              <el-dropdown-menu>
                <div class="dropdown-title">切换演示角色（PRD 表 2-1）</div>
                <el-dropdown-item v-for="a in accounts" :key="a.userName" :command="a.userName" :disabled="a.userName===user?.userName">
                  {{ a.displayName }} · {{ a.userName }}
                </el-dropdown-item>
                <el-dropdown-item divided command="logout">退出登录</el-dropdown-item>
              </el-dropdown-menu>
            </template>
          </el-dropdown>
        </div>
      </header>

      <main class="content fade-in">
        <router-view :key="route.fullPath" />
      </main>
    </div>
  </div>
</template>

<style scoped>
.shell{display:flex;height:100vh;position:relative;z-index:1}
.sidebar{width:238px;flex:0 0 238px;height:100vh;display:flex;flex-direction:column;
  background:linear-gradient(180deg,#0b241a 0%,#071610 100%);
  border-right:1px solid var(--tm-border);position:relative;z-index:2}
.sidebar::after{content:"";position:absolute;right:-1px;top:0;bottom:0;width:1px;background:linear-gradient(180deg,transparent,rgba(0,230,118,.5),transparent)}
.brand{display:flex;align-items:center;gap:12px;padding:22px 18px 18px;border-bottom:1px solid var(--tm-border)}
.brand-mark{width:38px;height:38px;display:grid;place-items:center;border-radius:11px;
  background:linear-gradient(145deg,var(--tm-primary),#00894a);color:#04140c;font-size:20px;font-weight:800;
  box-shadow:0 0 20px rgba(0,230,118,.35)}
.brand-mark span{transform:translateY(-1px)}
.brand-name{font-size:17px;font-weight:750;letter-spacing:.5px}.brand-name span{font-size:13px;color:var(--tm-text-sub);font-weight:500}
.brand-sub{font-size:9px;letter-spacing:1.3px;color:var(--tm-text-muted);margin-top:2px}
.side-section{padding:18px 20px 6px;font-size:11px;letter-spacing:1.5px;color:var(--tm-text-muted)}
.nav{display:flex;flex-direction:column;gap:3px;padding:0 10px}
.nav-item{position:relative;display:flex;align-items:center;gap:11px;padding:11px 13px;border-radius:9px;
  color:var(--tm-text-sub);text-decoration:none;font-size:14px;transition:.2s}
.nav-item:hover{background:rgba(0,230,118,.07);color:var(--tm-text)}
.nav-item.router-link-active{background:linear-gradient(90deg,rgba(0,230,118,.16),rgba(0,230,118,.03));color:var(--tm-primary);font-weight:600}
.nav-item.router-link-active::before{content:"";position:absolute;left:-10px;top:20%;height:60%;width:3px;border-radius:0 3px 3px 0;background:var(--tm-primary);box-shadow:var(--tm-glow)}
.nav-line{display:none}
.side-foot{margin-top:auto;padding:16px 18px;border-top:1px solid var(--tm-border);font-size:11px;color:var(--tm-text-muted)}
.map-chip{display:flex;align-items:center;gap:7px;margin-bottom:8px;color:var(--tm-text-sub)}
.version{font-size:10px}
.main{flex:1;display:flex;flex-direction:column;min-width:0;position:relative;z-index:2}
.topbar{height:62px;flex:0 0 62px;display:flex;align-items:center;justify-content:space-between;
  padding:0 24px;border-bottom:1px solid var(--tm-border);background:rgba(6,20,14,.7);backdrop-filter:blur(10px)}
.crumb{font-size:14px;color:var(--tm-text-sub)}.crumb b{color:var(--tm-text);font-weight:650}
.top-actions{display:flex;align-items:center;gap:18px}
.clock{font-size:12px;color:var(--tm-text-muted)}
.user-chip{display:flex;align-items:center;gap:9px;background:rgba(0,230,118,.06);border:1px solid var(--tm-border);
  border-radius:24px;padding:5px 10px 5px 5px;color:var(--tm-text);cursor:pointer;font-size:13px}
.avatar{width:26px;height:26px;border-radius:50%;display:grid;place-items:center;background:linear-gradient(145deg,#00e676,#00894a);color:#04140c;font-weight:700}
.dropdown-title{padding:8px 12px;font-size:11px;color:var(--tm-text-muted)}
.content{flex:1;overflow:auto;padding:22px 24px 30px}
</style>
