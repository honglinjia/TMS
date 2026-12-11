<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const warnings = ref([])
const loading = ref(false)
const scanning = ref(false)
const filter = reactive({ type: null, status: null })
const typeText = { Stay: '长时间停留', OverSpeed: '超速', Deviation: '偏航' }
const typeTag = { Stay: 'warn', OverSpeed: 'danger', Deviation: 'danger' }
const statusText = { Open: '待处理', Acknowledged: '已确认', Resolved: '已解决' }
const statusTag = { Open: 'danger', Acknowledged: 'warn', Resolved: 'green' }

const replayDialog = ref(false)
const replay = ref({ points: [] })
const currentWaybill = ref('')

async function load() {
  loading.value = true
  try {
    warnings.value = await api.trackWarnings({ type: filter.type || undefined, status: filter.status || undefined })
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}

async function scan() {
  scanning.value = true
  try {
    const r = await api.trackScan()
    ElMessage.success(`扫描完成：新建 ${r.created ?? r.Created ?? 0} 条，去重 ${r.skipped ?? r.Skipped ?? 0} 条，覆盖 ${r.totalWaybills ?? r.TotalWaybills ?? 0} 单`)
    await load()
  } catch (e) { ElMessage.error(e.message) } finally { scanning.value = false }
}

async function ack(row) {
  try { await api.trackAck(row.id || row.Id); ElMessage.success('已确认预警'); await load() }
  catch (e) { ElMessage.error(e.message) }
}

async function resolve(row) {
  try { await api.trackResolve(row.id || row.Id, 'Web 端处理完成'); ElMessage.success('预警已解决'); await load() }
  catch (e) { ElMessage.error(e.message) }
}

async function openReplay(row) {
  currentWaybill.value = row.waybillNo || row.WaybillNo || ''
  try {
    replay.value = await api.trackReplay(row.waybillId || row.WaybillId)
    replayDialog.value = true
  } catch (e) { ElMessage.error(e.message) }
}

onMounted(load)
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>轨迹预警</h2>
        <p>TRK-01~04 · 轨迹回放、长时间停留 / 超速 / 偏航预警，阈值可配置（WGS84 坐标）</p>
      </div>
      <div class="head-actions">
        <el-select v-model="filter.type" placeholder="全部类型" clearable size="default" style="width:130px" @change="load">
          <el-option label="长时间停留" value="Stay" /><el-option label="超速" value="OverSpeed" /><el-option label="偏航" value="Deviation" />
        </el-select>
        <el-select v-model="filter.status" placeholder="全部状态" clearable size="default" style="width:120px" @change="load">
          <el-option label="待处理" value="Open" /><el-option label="已确认" value="Acknowledged" /><el-option label="已解决" value="Resolved" />
        </el-select>
        <el-button type="primary" :loading="scanning" @click="scan">扫描预警</el-button>
      </div>
    </div>

    <el-card class="panel">
      <template #header><span>预警列表（{{ warnings.length }}）</span></template>
      <el-table :data="warnings" size="small" empty-text="暂无预警，点击「扫描预警」生成">
        <el-table-column label="类型" width="110">
          <template #default="{ row }"><el-tag :type="typeTag[row.warningType] || 'info'" size="small">{{ typeText[row.warningType] || row.warningType }}</el-tag></template>
        </el-table-column>
        <el-table-column prop="title" label="标题" min-width="160" />
        <el-table-column prop="waybillNo" label="运单号" width="150" />
        <el-table-column label="实测 / 阈值" width="130" align="center">
          <template #default="{ row }">{{ row.value }} / {{ row.threshold }}</template>
        </el-table-column>
        <el-table-column prop="locationText" label="位置" min-width="150" />
        <el-table-column label="状态" width="100">
          <template #default="{ row }"><el-tag :type="statusTag[row.status] || 'info'" size="small">{{ statusText[row.status] || row.status }}</el-tag></template>
        </el-table-column>
        <el-table-column label="发生时间" width="160">
          <template #default="{ row }">{{ (row.occurTime || '').replace('T', ' ').slice(0, 16) }}</template>
        </el-table-column>
        <el-table-column label="操作" width="200" fixed="right">
          <template #default="{ row }">
            <el-button link type="primary" size="small" @click="openReplay(row)">回放</el-button>
            <el-button v-if="row.status === 'Open'" link type="warning" size="small" @click="ack(row)">确认</el-button>
            <el-button v-if="row.status !== 'Resolved'" link type="success" size="small" @click="resolve(row)">解决</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-dialog v-model="replayDialog" :title="`轨迹回放 · ${currentWaybill}`" width="640px">
      <div v-if="replay.points?.length" class="replay">
        <div class="replay-line"></div>
        <div v-for="(p, i) in replay.points" :key="i" class="replay-point">
          <div class="replay-dot"></div>
          <div class="replay-info">
            <div class="replay-node">{{ p.node }}</div>
            <div class="replay-meta">{{ (p.time || '').replace('T', ' ').slice(0, 16) }} · {{ p.longitude }}, {{ p.latitude }}</div>
          </div>
        </div>
      </div>
      <el-empty v-else description="该运单暂无节点数据" />
      <template #footer><el-button @click="replayDialog = false">关闭</el-button></template>
    </el-dialog>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:20px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.head-actions{display:flex;gap:10px}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.replay{position:relative;padding-left:8px;max-height:440px;overflow:auto}
.replay-line{position:absolute;left:15px;top:12px;bottom:12px;width:2px;background:linear-gradient(180deg,var(--tm-primary),var(--tm-primary-dim))}
.replay-point{position:relative;display:flex;gap:16px;margin-bottom:20px}
.replay-dot{width:16px;height:16px;border-radius:50%;background:var(--tm-primary);border:3px solid var(--tm-bg);box-shadow:var(--tm-glow);flex-shrink:0;z-index:1}
.replay-info{background:var(--tm-panel-solid);border:1px solid var(--tm-border);border-radius:10px;padding:10px 14px;flex:1}
.replay-node{color:var(--tm-text);font-size:13px;font-weight:600}
.replay-meta{color:var(--tm-text-muted);font-size:12px;margin-top:4px}
</style>
