<script setup>
import { ref, reactive, onMounted, computed } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const loading = ref(false)
const overview = ref(null)
const carriers = ref([])
const fees = ref([])
const range = ref([])
const sortBy = ref('onTimeRate')
const feeDimension = ref('carrier')

const sortOptions = [
  ['onTimeRate', '准时率'], ['exceptionRate', '异常率'], ['avgDurationHours', '平均时长'], ['waybillCount', '运单量']
]
const dimensionOptions = [['carrier', '按承运商'], ['month', '按月份'], ['vehicletype', '按车型']]

function query() {
  const q = {}
  if (range.value?.length === 2) {
    q.from = new Date(range.value[0]).toISOString()
    q.to = new Date(range.value[1]).toISOString()
  }
  return q
}

async function load() {
  loading.value = true
  try {
    const q = query()
    const [ov, ca, fe] = await Promise.all([
      api.reportOverview(q),
      api.reportCarriers({ ...q, sortBy: sortBy.value, desc: true }),
      api.reportFees({ ...q, dimension: feeDimension.value })
    ])
    overview.value = ov
    carriers.value = ca || []
    fees.value = fe || []
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}

async function exportCsv(type) {
  try {
    const res = await api.reportExport({ ...query(), type, sortBy: sortBy.value })
    const blob = new Blob(['\uFEFF' + res.content], { type: res.contentType || 'text/csv' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url; a.download = res.fileName; a.click()
    URL.revokeObjectURL(url)
    ElMessage.success('已导出 ' + res.fileName)
  } catch (e) { ElMessage.error(e.message) }
}

const maxFee = computed(() => Math.max(1, ...fees.value.map(f => f.amount || f.Amount || 0)))
const kpis = computed(() => overview.value ? [
  { label: '订单量', value: overview.value.orderCount ?? overview.value.OrderCount ?? 0, unit: '单', icon: 'Document' },
  { label: '运单量', value: overview.value.waybillCount ?? overview.value.WaybillCount ?? 0, unit: '单', icon: 'Van' },
  { label: '准时送达率', value: overview.value.onTimeRate ?? overview.value.OnTimeRate ?? 0, unit: '%', icon: 'Timer' },
  { label: '异常率', value: overview.value.exceptionRate ?? overview.value.ExceptionRate ?? 0, unit: '%', icon: 'Warning' },
  { label: '费用总额', value: overview.value.totalAmount ?? overview.value.TotalAmount ?? 0, unit: '元', icon: 'Wallet' }
] : [])

onMounted(load)
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>运营报表看板</h2>
        <p>REP-01~04 · 多维运营指标、承运商履约 KPI、费用趋势与导出</p>
      </div>
      <div class="head-actions">
        <el-date-picker v-model="range" type="daterange" range-separator="至" start-placeholder="开始日期" end-placeholder="结束日期" value-format="YYYY-MM-DD" style="width:260px" />
        <el-button type="primary" @click="load">查询</el-button>
      </div>
    </div>

    <div class="kpi-grid">
      <div v-for="k in kpis" :key="k.label" class="kpi-card">
        <div class="kpi-icon"><el-icon><component :is="k.icon" /></el-icon></div>
        <div class="kpi-label">{{ k.label }}</div>
        <div class="kpi-value">{{ k.value }}<span class="kpi-unit">{{ k.unit }}</span></div>
      </div>
    </div>

    <div class="grid-2">
      <el-card class="panel">
        <template #header>
          <div class="panel-head">
            <span>承运商履约 KPI</span>
            <div>
              <el-select v-model="sortBy" size="small" style="width:120px" @change="load">
                <el-option v-for="o in sortOptions" :key="o[0]" :label="o[1]" :value="o[0]" />
              </el-select>
              <el-button size="small" style="margin-left:8px" @click="exportCsv('carrier')">导出</el-button>
            </div>
          </div>
        </template>
        <el-table :data="carriers" size="small" empty-text="暂无承运商数据">
          <el-table-column prop="carrierName" label="承运商" min-width="110" />
          <el-table-column prop="waybillCount" label="运单量" width="80" align="center" />
          <el-table-column label="准时率" width="130">
            <template #default="{ row }">
              <el-progress :percentage="Math.round((row.onTimeRate || 0) * 100)" :stroke-width="8" color="#00e676" />
            </template>
          </el-table-column>
          <el-table-column label="异常率" width="100" align="center">
            <template #default="{ row }">{{ Math.round((row.exceptionRate || 0) * 100) }}%</template>
          </el-table-column>
          <el-table-column label="平均时长" width="100" align="center">
            <template #default="{ row }">{{ row.avgDurationHours || 0 }}h</template>
          </el-table-column>
        </el-table>
      </el-card>

      <el-card class="panel">
        <template #header>
          <div class="panel-head">
            <span>费用分析</span>
            <div>
              <el-select v-model="feeDimension" size="small" style="width:110px" @change="load">
                <el-option v-for="o in dimensionOptions" :key="o[0]" :label="o[1]" :value="o[0]" />
              </el-select>
              <el-button size="small" style="margin-left:8px" @click="exportCsv('fee')">导出</el-button>
            </div>
          </div>
        </template>
        <div v-if="fees.length" class="bar-chart">
          <div v-for="f in fees" :key="f.key" class="bar-row">
            <div class="bar-label">{{ f.key }}</div>
            <div class="bar-track">
              <div class="bar-fill" :style="{ width: Math.max(2, ((f.amount || f.Amount || 0) / maxFee) * 100) + '%' }"></div>
            </div>
            <div class="bar-value">¥{{ f.amount ?? f.Amount }} <span class="bar-pct">{{ f.ratio ?? f.Ratio ?? 0 }}%</span></div>
          </div>
        </div>
        <el-empty v-else description="暂无费用数据（费用结算后显示）" :image-size="70" />
      </el-card>
    </div>

    <el-card class="panel" v-if="overview?.trend?.length">
      <template #header><span>订单趋势（近 30 天）</span></template>
      <div class="trend-row">
        <div v-for="t in overview.trend" :key="t.date" class="trend-item">
          <div class="trend-bar" :style="{ height: Math.max(6, (t.count || 0) * 18) + 'px' }"></div>
          <div class="trend-date">{{ (t.date || '').slice(5) }}</div>
        </div>
      </div>
    </el-card>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:20px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.head-actions{display:flex;gap:10px}
.kpi-grid{display:grid;grid-template-columns:repeat(5,1fr);gap:14px;margin-bottom:18px}
.kpi-card{position:relative;background:var(--tm-panel);border:1px solid var(--tm-border);border-radius:var(--tm-radius);padding:18px 16px;overflow:hidden}
.kpi-card::after{content:"";position:absolute;right:-20px;top:-20px;width:80px;height:80px;border-radius:50%;background:radial-gradient(circle,rgba(0,230,118,.18),transparent 70%)}
.kpi-icon{color:var(--tm-primary);font-size:20px;margin-bottom:8px}
.kpi-label{color:var(--tm-text-sub);font-size:12px}
.kpi-value{color:var(--tm-text);font-size:26px;font-weight:700;margin-top:4px}
.kpi-unit{font-size:12px;color:var(--tm-text-muted);margin-left:4px;font-weight:400}
.grid-2{display:grid;grid-template-columns:1.2fr 1fr;gap:16px;margin-bottom:16px}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.panel-head{display:flex;justify-content:space-between;align-items:center;width:100%}
.bar-chart{padding:8px 4px}
.bar-row{display:flex;align-items:center;gap:10px;margin-bottom:14px}
.bar-label{width:90px;color:var(--tm-text-sub);font-size:12px;text-align:right;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.bar-track{flex:1;height:12px;background:rgba(0,230,118,.08);border-radius:6px;overflow:hidden}
.bar-fill{height:100%;background:linear-gradient(90deg,var(--tm-primary-deep),var(--tm-primary));border-radius:6px;box-shadow:var(--tm-glow)}
.bar-value{width:120px;color:var(--tm-text);font-size:12px}
.bar-pct{color:var(--tm-text-muted);margin-left:4px}
.trend-row{display:flex;align-items:flex-end;gap:6px;height:110px;padding-top:10px}
.trend-item{flex:1;display:flex;flex-direction:column;align-items:center;justify-content:flex-end;height:100%}
.trend-bar{width:70%;background:linear-gradient(180deg,var(--tm-primary),var(--tm-primary-dim));border-radius:3px 3px 0 0;min-height:6px}
.trend-date{font-size:10px;color:var(--tm-text-muted);margin-top:6px}
@media(max-width:1100px){.kpi-grid{grid-template-columns:repeat(2,1fr)}.grid-2{grid-template-columns:1fr}}
</style>
