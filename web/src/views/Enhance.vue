<script setup>
import { ref, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const tab = ref('loadplan')
const loading = ref(false)
const waybills = ref([])
const waybillId = ref('')

// DIS-04 配载
const stops = ref([
  { name: 'A点', longitude: 113.26, latitude: 23.13, weight: 1, volume: 1, timeWindowStart: '', timeWindowEnd: '' },
  { name: 'B点', longitude: 116.40, latitude: 39.90, weight: 1, volume: 1, timeWindowStart: '', timeWindowEnd: '' }
])
const vehicleId = ref('')
const loadResult = ref(null)

// TRK-01 定位
const point = ref({ longitude: 113.30, latitude: 23.15, speed: 60, occurTime: '', locationText: '高速服务区' })
const points = ref([])

// TRK-02 围栏
const fence = ref({ name: '提货点围栏', centerLng: 113.26, centerLat: 23.13, radiusMeters: 5000, triggerNode: 'Pickup' })
const fences = ref([])
const fenceEvents = ref([])
const checkPoint = ref({ longitude: 113.26, latitude: 23.13 })

// FIN-02 试算
const estimate = ref({ distance: 1900, waitingHours: 2, weight: 1, stage: 'waybill' })
const estimates = ref([])
const compareAmount = ref(2000)

// RPT-05 订阅
const subscriptions = ref([])
const subForm = ref({ name: '运营周报', reportType: 'carrier', frequency: 'Weekly', recipients: 'ops@example.com' })

const nodeOptions = [['Pickup', '提货'], ['Departure', '出发'], ['Transit', '中转'], ['Arrival', '到达'], ['Signed', '签收']]

const vehicleOptions = ref([])

async function loadBase() {
  try {
    const [wbs, vs] = await Promise.all([api.waybills(), api.vehicles()])
    waybills.value = Array.isArray(wbs) ? wbs : (wbs.items || [])
    vehicleOptions.value = Array.isArray(vs) ? vs : (vs.items || [])
    if (waybills.value.length && !waybillId.value) waybillId.value = waybills.value[0].id
    if (vehicleOptions.value.length && !vehicleId.value) vehicleId.value = vehicleOptions.value[0].id
    await loadSubscriptions()
  } catch (e) { ElMessage.error(e.message) }
}

async function loadSubscriptions() {
  try { subscriptions.value = await api.subscriptions() } catch (e) { ElMessage.error(e.message) }
}

function nowIso() { return new Date().toISOString() }

async function doValidate() {
  loading.value = true
  try {
    const body = { vehicleId: vehicleId.value, stops: stops.value.map(s => ({
      ...s,
      timeWindowStart: s.timeWindowStart ? new Date(s.timeWindowStart).toISOString() : null,
      timeWindowEnd: s.timeWindowEnd ? new Date(s.timeWindowEnd).toISOString() : null
    })) }
    loadResult.value = await api.loadplanValidate(body)
    ElMessage[loadResult.value.valid ? 'success' : 'warning'](loadResult.value.explanation)
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}

function addStop() {
  stops.value.push({ name: `点${stops.value.length + 1}`, longitude: 113, latitude: 23, weight: 1, volume: 1, timeWindowStart: '', timeWindowEnd: '' })
}

async function doReportPoint() {
  if (!waybillId.value) return ElMessage.warning('请先选择运单')
  try {
    await api.pointReport(waybillId.value, { ...point.value, occurTime: point.value.occurTime || nowIso() })
    ElMessage.success('定位点已上报')
    await loadPoints()
  } catch (e) { ElMessage.error(e.message) }
}
async function loadPoints() {
  if (!waybillId.value) return
  try { points.value = await api.pointList(waybillId.value) } catch (e) { ElMessage.error(e.message) }
}

async function doCreateFence() {
  if (!waybillId.value) return ElMessage.warning('请先选择运单')
  try {
    await api.geofenceCreate(waybillId.value, fence.value)
    ElMessage.success('围栏已创建')
    await loadFences()
  } catch (e) { ElMessage.error(e.message) }
}
async function loadFences() {
  if (!waybillId.value) return
  try {
    const [f, ev] = await Promise.all([api.geofenceList(waybillId.value), api.geofenceEvents(waybillId.value)])
    fences.value = f || []; fenceEvents.value = ev || []
  } catch (e) { ElMessage.error(e.message) }
}
async function doCheckFence() {
  if (!waybillId.value) return ElMessage.warning('请先选择运单')
  try {
    const ev = await api.geofenceCheck(waybillId.value, { ...checkPoint.value, occurTime: nowIso() })
    ElMessage.success(ev.length ? `触发 ${ev.map(e => e.event === 'Enter' ? '进入' : '离开').join('、')} 事件` : '未跨越围栏边界')
    await loadFences()
  } catch (e) { ElMessage.error(e.message) }
}

async function doEstimate() {
  try {
    const r = await api.estimateCreate({ ...estimate.value, waybillId: waybillId.value || null })
    ElMessage.success(`试算金额 ¥${r.estimatedAmount}`)
    estimate.value.__id = r.id
    await loadEstimates()
  } catch (e) { ElMessage.error(e.message) }
}
async function loadEstimates() {
  try { estimates.value = await api.estimateList({}) } catch (e) { ElMessage.error(e.message) }
}
async function doCompare(row) {
  try {
    const r = await api.estimateCompare(row.id, compareAmount.value)
    ElMessage.success(`差异 ¥${r.difference}：${r.reason}`)
    await loadEstimates()
  } catch (e) { ElMessage.error(e.message) }
}

async function doUpsertSub() {
  try { await api.subscriptionUpsert(subForm.value); ElMessage.success('订阅已保存'); await loadSubscriptions() }
  catch (e) { ElMessage.error(e.message) }
}
async function doSendDue() {
  try {
    const r = await api.subscriptionSendDue(true)
    ElMessage.success(`已发送 ${r.sentCount} 份报表`)
    await loadSubscriptions()
  } catch (e) { ElMessage.error(e.message) }
}
async function doToggleSub(row) {
  try { await api.subscriptionToggle(row.id, row.status === 'Paused'); await loadSubscriptions() }
  catch (e) { ElMessage.error(e.message) }
}

onMounted(() => { loadBase(); loadPoints(); loadFences(); loadEstimates() })
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div><h2>一期增强</h2><p>P1 剩余项：多点配载 · 定位接入 · 电子围栏 · 费用试算 · 周期订阅</p></div>
      <div class="head-actions">
        <el-select v-model="waybillId" placeholder="选择运单" size="small" style="width:220px" @change="loadPoints();loadFences()">
          <el-option v-for="w in waybills" :key="w.id" :label="w.waybillNo || w.id" :value="w.id" />
        </el-select>
      </div>
    </div>

    <el-tabs v-model="tab" class="enhance-tabs">
      <!-- DIS-04 -->
      <el-tab-pane label="多点配载" name="loadplan">
        <el-card class="panel">
          <template #header><div class="panel-head"><span>DIS-04 配载校验（载重/容积/时间窗）</span><el-button size="small" type="primary" :loading="loading" @click="doValidate">校验</el-button></div></template>
          <div class="form-row">
            <span class="lbl">车辆</span>
            <el-select v-model="vehicleId" size="small" style="width:220px" placeholder="选择车辆">
              <el-option v-for="v in vehicleOptions" :key="v.id" :label="v.plateNo" :value="v.id" />
            </el-select>
            <el-button size="small" @click="addStop">添加节点</el-button>
          </div>
          <el-table :data="stops" size="small" border>
            <el-table-column label="节点名" width="120"><template #default="{ row }"><el-input v-model="row.name" size="small" /></template></el-table-column>
            <el-table-column label="经度" width="110"><template #default="{ row }"><el-input-number v-model="row.longitude" size="small" :precision="4" :controls="false" /></template></el-table-column>
            <el-table-column label="纬度" width="110"><template #default="{ row }"><el-input-number v-model="row.latitude" size="small" :precision="4" :controls="false" /></template></el-table-column>
            <el-table-column label="重量(t)" width="110"><template #default="{ row }"><el-input-number v-model="row.weight" size="small" :min="0" :controls="false" /></template></el-table-column>
            <el-table-column label="容积(m³)" width="110"><template #default="{ row }"><el-input-number v-model="row.volume" size="small" :min="0" :controls="false" /></template></el-table-column>
            <el-table-column label="操作" width="70"><template #default="{ $index }"><el-button size="small" text type="danger" @click="stops.splice($index,1)">删</el-button></template></el-table-column>
          </el-table>
          <div v-if="loadResult" class="result-box" :class="loadResult.valid ? 'ok' : 'bad'">
            <b>{{ loadResult.valid ? '校验通过' : '存在阻断项' }}</b>
            <div v-for="(v,i) in loadResult.violations" :key="'v'+i">· {{ v }}</div>
            <div v-for="(c,i) in loadResult.conflicts" :key="'c'+i">· {{ c }}</div>
            <div class="muted">线路顺序：{{ (loadResult.orderedStops||[]).map(s=>s.name).join(' → ') }}</div>
          </div>
        </el-card>
      </el-tab-pane>

      <!-- TRK-01 -->
      <el-tab-pane label="定位接入" name="track">
        <div class="grid-2">
          <el-card class="panel">
            <template #header><span>TRK-01 上报定位点（30 秒/点）</span></template>
            <div class="form-grid">
              <label>经度 <el-input-number v-model="point.longitude" :precision="4" :controls="false" size="small" /></label>
              <label>纬度 <el-input-number v-model="point.latitude" :precision="4" :controls="false" size="small" /></label>
              <label>速度(km/h) <el-input-number v-model="point.speed" :min="0" :controls="false" size="small" /></label>
              <label>位置 <el-input v-model="point.locationText" size="small" /></label>
            </div>
            <el-button type="primary" size="small" style="margin-top:12px" @click="doReportPoint">上报定位</el-button>
          </el-card>
          <el-card class="panel">
            <template #header><div class="panel-head"><span>轨迹点（{{ points.length }}）</span><el-button size="small" @click="loadPoints">刷新</el-button></div></template>
            <el-table :data="points" size="small" max-height="300">
              <el-table-column prop="occurTime" label="时间" width="170" />
              <el-table-column prop="longitude" label="经度" width="100" />
              <el-table-column prop="latitude" label="纬度" width="100" />
              <el-table-column prop="speed" label="速度" width="80" />
              <el-table-column prop="locationText" label="位置" />
            </el-table>
          </el-card>
        </div>
      </el-tab-pane>

      <!-- TRK-02 -->
      <el-tab-pane label="电子围栏" name="fence">
        <div class="grid-2">
          <el-card class="panel">
            <template #header><span>TRK-02 创建围栏</span></template>
            <div class="form-grid">
              <label>名称 <el-input v-model="fence.name" size="small" /></label>
              <label>中心经度 <el-input-number v-model="fence.centerLng" :precision="4" :controls="false" size="small" /></label>
              <label>中心纬度 <el-input-number v-model="fence.centerLat" :precision="4" :controls="false" size="small" /></label>
              <label>半径(米) <el-input-number v-model="fence.radiusMeters" :min="1" size="small" /></label>
              <label>触发节点 <el-select v-model="fence.triggerNode" size="small"><el-option v-for="o in nodeOptions" :key="o[0]" :label="o[1]" :value="o[0]" /></el-select></label>
            </div>
            <el-button type="primary" size="small" style="margin-top:12px" @click="doCreateFence">创建围栏</el-button>
            <el-divider />
            <div class="form-grid">
              <label>打点经度 <el-input-number v-model="checkPoint.longitude" :precision="4" :controls="false" size="small" /></label>
              <label>打点纬度 <el-input-number v-model="checkPoint.latitude" :precision="4" :controls="false" size="small" /></label>
            </div>
            <el-button size="small" style="margin-top:12px" @click="doCheckFence">检测进出</el-button>
          </el-card>
          <el-card class="panel">
            <template #header><div class="panel-head"><span>围栏（{{ fences.length }}）/ 事件（{{ fenceEvents.length }}）</span><el-button size="small" @click="loadFences">刷新</el-button></div></template>
            <el-table :data="fences" size="small" max-height="180"><el-table-column prop="name" label="围栏" /><el-table-column prop="radiusMeters" label="半径(m)" width="90" /><el-table-column prop="isActive" label="启用" width="70" /></el-table>
            <el-table :data="fenceEvents" size="small" max-height="180" style="margin-top:8px">
              <el-table-column prop="geofenceName" label="围栏" /><el-table-column prop="event" label="事件" width="80" /><el-table-column prop="occurTime" label="时间" width="170" />
            </el-table>
          </el-card>
        </div>
      </el-tab-pane>

      <!-- FIN-02 -->
      <el-tab-pane label="费用试算" name="estimate">
        <div class="grid-2">
          <el-card class="panel">
            <template #header><span>FIN-02 费用试算</span></template>
            <div class="form-grid">
              <label>里程(km) <el-input-number v-model="estimate.distance" :min="0" size="small" /></label>
              <label>等待(h) <el-input-number v-model="estimate.waitingHours" :min="0" size="small" /></label>
              <label>重量(t) <el-input-number v-model="estimate.weight" :min="0" size="small" /></label>
            </div>
            <el-button type="primary" size="small" style="margin-top:12px" @click="doEstimate">生成试算</el-button>
          </el-card>
          <el-card class="panel">
            <template #header><div class="panel-head"><span>试算记录（{{ estimates.length }}）</span><el-button size="small" @click="loadEstimates">刷新</el-button></div></template>
            <el-table :data="estimates" size="small" max-height="300">
              <el-table-column prop="stage" label="阶段" width="90" />
              <el-table-column prop="estimatedAmount" label="试算" width="100" />
              <el-table-column prop="finalAmount" label="最终" width="100" />
              <el-table-column prop="difference" label="差异" width="90" />
              <el-table-column prop="differenceReason" label="原因" min-width="140" />
              <el-table-column label="对比" width="90"><template #default="{ row }"><el-button size="small" text type="primary" @click="doCompare(row)">对比</el-button></template></el-table-column>
            </el-table>
            <div class="form-row"><span class="lbl">对比最终金额</span><el-input-number v-model="compareAmount" :min="0" size="small" /></div>
          </el-card>
        </div>
      </el-tab-pane>

      <!-- RPT-05 -->
      <el-tab-pane label="周期订阅" name="subscription">
        <div class="grid-2">
          <el-card class="panel">
            <template #header><span>RPT-05 新建订阅</span></template>
            <div class="form-grid">
              <label>名称 <el-input v-model="subForm.name" size="small" /></label>
              <label>报表 <el-select v-model="subForm.reportType" size="small"><el-option label="运营总览" value="overview" /><el-option label="承运商KPI" value="carrier" /><el-option label="费用分析" value="fees" /></el-select></label>
              <label>频率 <el-select v-model="subForm.frequency" size="small"><el-option label="每日" value="Daily" /><el-option label="每周" value="Weekly" /><el-option label="每月" value="Monthly" /></el-select></label>
              <label>收件人 <el-input v-model="subForm.recipients" size="small" /></label>
            </div>
            <el-button type="primary" size="small" style="margin-top:12px" @click="doUpsertSub">保存订阅</el-button>
          </el-card>
          <el-card class="panel">
            <template #header><div class="panel-head"><span>订阅列表（{{ subscriptions.length }}）</span><el-button size="small" type="primary" @click="doSendDue">立即发送</el-button></div></template>
            <el-table :data="subscriptions" size="small" max-height="320">
              <el-table-column prop="name" label="名称" />
              <el-table-column prop="frequency" label="频率" width="80" />
              <el-table-column prop="recipients" label="收件人" width="130" />
              <el-table-column prop="sendCount" label="发送次数" width="90" />
              <el-table-column prop="status" label="状态" width="90" />
              <el-table-column label="操作" width="80"><template #default="{ row }"><el-button size="small" text type="primary" @click="doToggleSub(row)">{{ row.status === 'Paused' ? '启用' : '暂停' }}</el-button></template></el-table-column>
            </el-table>
          </el-card>
        </div>
      </el-tab-pane>
    </el-tabs>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:18px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.enhance-tabs :deep(.el-tabs__item){color:var(--tm-text-sub)}
.enhance-tabs :deep(.el-tabs__item.is-active){color:var(--tm-primary)}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.panel-head{display:flex;justify-content:space-between;align-items:center;width:100%}
.grid-2{display:grid;grid-template-columns:1fr 1fr;gap:16px}
.form-row{display:flex;align-items:center;gap:10px;margin-bottom:12px}
.lbl{color:var(--tm-text-sub);font-size:12px;min-width:80px}
.form-grid{display:grid;grid-template-columns:1fr 1fr;gap:12px}
.form-grid label{display:flex;flex-direction:column;gap:6px;color:var(--tm-text-sub);font-size:12px}
.result-box{margin-top:14px;padding:12px;border-radius:8px;font-size:13px;line-height:1.8}
.result-box.ok{background:rgba(0,230,118,.08);border:1px solid rgba(0,230,118,.3);color:var(--tm-primary)}
.result-box.bad{background:rgba(255,86,86,.08);border:1px solid rgba(255,86,86,.3);color:#ff8a8a}
.result-box .muted{color:var(--tm-text-sub);font-size:12px;margin-top:6px}
@media(max-width:1100px){.grid-2,.form-grid{grid-template-columns:1fr}}
</style>
