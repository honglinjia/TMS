<script setup>
import { ref, onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { api, currentUser } from '../api'

const router = useRouter()
const data = ref(null)
const map = ref(null)
const loading = ref(true)

const statusName = { PendingDispatch: '待调度', Dispatched: '已派车', PickedUp: '已提货', InTransit: '运输中', Signed: '已签收', PodReceived: '已回单', Settled: '已结算', Exception: '异常中', Cancelled: '已取消' }

async function load() {
  loading.value = true
  try {
    data.value = await api.dashboard()
    map.value = await api.mapConfig()
  } catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}
onMounted(load)
</script>

<template>
  <div v-loading="loading">
    <div class="hero tech-card pad">
      <div>
        <div class="eyebrow">OPERATION OVERVIEW / 实时运营</div>
        <h2>早上好，{{ currentUser()?.displayName }} <span class="wave">👋</span></h2>
        <p class="sub">今天是 {{ new Date().toLocaleDateString('zh-CN', { year:'numeric', month:'long', day:'numeric', weekday:'long' }) }} · 运输网络运行平稳</p>
      </div>
      <div class="hero-side">
        <span class="tag green"><i class="dot pulse" />数据实时同步</span>
        <el-button @click="load" :icon="'Refresh'">刷新数据</el-button>
      </div>
    </div>

    <div class="stats">
      <div class="stat-card"><div class="stat-label">运输订单总数</div><div class="stat-value">{{ data?.totalOrders ?? '—' }}</div><div class="stat-foot">全生命周期订单</div></div>
      <div class="stat-card"><div class="stat-label">待调度运单</div><div class="stat-value warn">{{ data?.pendingDispatch ?? '—' }}</div><div class="stat-foot">已审核进入运单池</div></div>
      <div class="stat-card"><div class="stat-label">在途运单</div><div class="stat-value">{{ data?.inTransit ?? '—' }}</div><div class="stat-foot">提货 / 运输中</div></div>
      <div class="stat-card"><div class="stat-label">未闭环异常</div><div class="stat-value danger">{{ data?.exceptions ?? '—' }}</div><div class="stat-foot">需调度 / 主管跟进</div></div>
      <div class="stat-card"><div class="stat-label">待处理对账</div><div class="stat-value warn">{{ data?.pendingStatements ?? '—' }}</div><div class="stat-foot">待确认 / 有差异</div></div>
      <div class="stat-card"><div class="stat-label">近 30 天费用</div><div class="stat-value">¥{{ Number(data?.monthAmount || 0).toLocaleString('zh-CN', { minimumFractionDigits: 2 }) }}</div><div class="stat-foot">按费用明细汇总</div></div>
    </div>

    <div class="grid2 mt16">
      <div class="tech-card pad">
        <div class="section-title">运单状态分布 <span class="section-sub">PRD 表 3-2 状态机</span></div>
        <div v-if="data?.statusDistribution?.length" class="bars">
          <div v-for="s in data.statusDistribution" :key="s.status" class="bar-row">
            <span class="bar-label">{{ statusName[s.status] || s.status }}</span>
            <div class="bar-track"><div class="bar-fill" :style="{ width: Math.min(100, s.count * 12) + '%' }" /></div>
            <b class="mono green">{{ s.count }}</b>
          </div>
        </div>
        <div v-else class="empty-hint">暂无运单数据</div>
      </div>

      <div class="tech-card pad">
        <div class="section-title">时效预警 <span class="section-sub">TRK-04 临近/超期到达</span></div>
        <div v-if="data?.alerts?.length" class="alerts">
          <div v-for="a in data.alerts" :key="a.waybillNo" class="alert">
            <span class="tag" :class="a.level === 'red' ? 'danger' : 'warn'"><i class="dot pulse" />{{ a.level === 'red' ? '已超期' : '临近' }}</span>
            <b class="mono">{{ a.waybillNo }}</b>
            <span class="muted">计划到达 {{ new Date(a.plannedArrivalTime).toLocaleString('zh-CN', { hour12: false }) }}</span>
          </div>
        </div>
        <div v-else class="empty-hint">暂无时效预警，运输节奏良好</div>
      </div>
    </div>

    <div class="grid2 mt16">
      <div class="tech-card pad">
        <div class="section-title">快捷入口 <span class="section-sub">按 PRD P0 闭环推进</span></div>
        <div class="shortcuts">
          <button @click="router.push('/orders')"><el-icon><Document /></el-icon><span>创建订单</span><small>ORD-01</small></button>
          <button @click="router.push('/dispatch')"><el-icon><Van /></el-icon><span>调度派车</span><small>DIS-03</small></button>
          <button @click="router.push('/execution')"><el-icon><Location /></el-icon><span>运输执行</span><small>EXE-01~05</small></button>
          <button @click="router.push('/finance')"><el-icon><Wallet /></el-icon><span>费用结算</span><small>FIN-03</small></button>
        </div>
      </div>
      <div class="tech-card pad">
        <div class="section-title">地图与端侧 <span class="section-sub">技术选型约束</span></div>
        <div class="tech-list">
          <div><span>地图服务</span><b class="green">天地图（NASG Tianditu）</b></div>
          <div><span>Key 配置</span><b :class="map?.configured ? 'green' : ''">{{ map?.configured ? '已配置（服务端代理）' : '未配置 · 前端仅占位' }}</b></div>
          <div><span>Web 工作台</span><b>Vue 3 + Element Plus</b></div>
          <div><span>司机 / 轻量端</span><b>Uniapp（H5 平台）</b></div>
          <div><span>后端框架</span><b>ABP Framework（.NET）</b></div>
        </div>
        <div class="map-note">合规约束：禁止 Google / Mapbox / 境外 OSM 瓦片；Key 不落前端，配置 Referer 白名单。</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.hero{display:flex;justify-content:space-between;align-items:center;padding:22px 24px;
  background:linear-gradient(110deg,rgba(0,230,118,.12),rgba(9,28,20,.9) 55%)}
.eyebrow{font-size:10px;letter-spacing:2px;color:var(--tm-primary);margin-bottom:8px}
h2{font-size:24px;margin:0 0 6px;font-weight:700}.wave{font-size:20px}
.hero-side{display:flex;align-items:center;gap:12px}
.stats{display:grid;grid-template-columns:repeat(6,1fr);gap:14px;margin-top:16px}
@media(max-width:1400px){.stats{grid-template-columns:repeat(3,1fr)}}
@media(max-width:800px){.stats{grid-template-columns:repeat(2,1fr)}}
.grid2{display:grid;grid-template-columns:1fr 1fr;gap:16px}
@media(max-width:1000px){.grid2{grid-template-columns:1fr}}
.bars{display:grid;gap:12px}
.bar-row{display:flex;align-items:center;gap:12px;font-size:12px}
.bar-label{width:70px;color:var(--tm-text-sub)}
.bar-track{flex:1;height:8px;background:rgba(0,230,118,.08);border-radius:8px;overflow:hidden}
.bar-fill{height:100%;background:linear-gradient(90deg,#00894a,#00e676);border-radius:8px;box-shadow:0 0 12px rgba(0,230,118,.3)}
.alerts{display:grid;gap:10px}
.alert{display:flex;align-items:center;gap:10px;font-size:12px;padding:8px 10px;background:rgba(0,230,118,.04);border-radius:8px}
.shortcuts{display:grid;grid-template-columns:repeat(4,1fr);gap:12px}
.shortcuts button{cursor:pointer;display:flex;flex-direction:column;align-items:flex-start;gap:8px;
  padding:16px;border:1px solid var(--tm-border);border-radius:11px;background:rgba(0,230,118,.04);
  color:var(--tm-text);transition:.2s}
.shortcuts button:hover{border-color:var(--tm-primary);transform:translateY(-2px);box-shadow:var(--tm-glow)}
.shortcuts .el-icon{font-size:22px;color:var(--tm-primary)}
.shortcuts span{font-size:13px;font-weight:600}.shortcuts small{color:var(--tm-text-muted);font-size:10px}
.tech-list{display:grid;gap:11px;font-size:13px}
.tech-list>div{display:flex;justify-content:space-between;padding-bottom:9px;border-bottom:1px dashed var(--tm-border)}
.tech-list span{color:var(--tm-text-muted)}
.map-note{margin-top:14px;padding:10px 12px;border-left:2px solid var(--tm-primary);background:rgba(0,230,118,.06);font-size:11px;color:var(--tm-text-sub);line-height:1.6}
</style>
