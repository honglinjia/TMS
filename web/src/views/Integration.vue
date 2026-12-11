<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { api } from '../api'

const endpoints = ref([])
const logs = ref([])
const loading = ref(false)
const syncing = ref({})

const systemText = { ERP: 'ERP', WMS: 'WMS', GPS: 'GPS', Finance: '财务' }
const directionText = { Inbound: '接入', Outbound: '推送' }
const directionTag = { Inbound: 'info', Outbound: 'success' }
const statusText = { Success: '成功', Failed: '失败', Retrying: '重试中' }
const statusTag = { Success: 'green', Failed: 'danger', Retrying: 'warn' }

async function load() {
  loading.value = true
  try {
    const [ep, lg] = await Promise.all([api.integrations(), api.integrationLogs()])
    endpoints.value = ep || []
    logs.value = lg || []
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}

async function toggle(row, enabled) {
  try {
    await api.integrationToggle(row.id || row.Id, enabled)
    ElMessage.success(enabled ? '已启用' : '已停用')
    await load()
  } catch (e) { ElMessage.error(e.message) }
}

async function doSync(row, retry = false) {
  const id = row.id || row.Id
  syncing.value[id] = true
  try {
    const key = `sync-${id}-${Date.now()}`
    const r = retry
      ? await api.integrationRetry(row.logId || row.LogId || id)
      : await api.integrationSync(id, key, { order: 'SYNC-TEST', ts: Date.now() })
    if (r.success ?? r.Success) ElMessage.success(`${retry ? '重试' : '同步'}成功 · 重试 ${r.retryCount ?? r.RetryCount} 次`)
    else ElMessage.warning(r.message || r.Message || '同步失败，请查看日志')
    await load()
  } catch (e) { ElMessage.error(e.message) } finally { syncing.value[id] = false }
}

onMounted(load)
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>扩展接口对接</h2>
        <p>INT-01~05 · ERP / WMS / GPS / 财务适配层，Mock 模式 + 指数退避重试 + 幂等 + 同步日志</p>
      </div>
      <el-button type="primary" @click="load">刷新</el-button>
    </div>

    <div class="ep-grid">
      <div v-for="ep in endpoints" :key="ep.id" class="ep-card">
        <div class="ep-head">
          <div class="ep-icon"><el-icon><component :is="ep.system === 'GPS' ? 'Location' : ep.system === 'Finance' ? 'Wallet' : 'Connection'" /></el-icon></div>
          <div>
            <div class="ep-name">{{ ep.name }}</div>
            <div class="ep-system">{{ systemText[ep.system] || ep.system }} · {{ directionText[ep.direction] || ep.direction }}</div>
          </div>
          <el-switch :model-value="ep.isEnabled" @change="v => toggle(ep, v)" style="margin-left:auto" />
        </div>
        <div class="ep-url">{{ ep.endpoint }}</div>
        <div class="ep-meta"><span>协议：{{ ep.protocol }}</span><span>频率：{{ ep.frequency }}</span></div>
        <div class="ep-tags">
          <el-tag size="small" :type="ep.useMock ? 'warn' : 'success'">{{ ep.useMock ? 'Mock 模式' : '真实接口' }}</el-tag>
          <el-tag size="small" :type="ep.direction === 'Outbound' ? 'success' : 'info'">{{ directionText[ep.direction] }}</el-tag>
        </div>
        <div class="ep-actions">
          <el-button type="primary" size="small" :loading="syncing[ep.id]" @click="doSync(ep)">立即同步</el-button>
        </div>
      </div>
    </div>

    <el-card class="panel">
      <template #header><span>同步日志（{{ logs.length }}）</span></template>
      <el-table :data="logs" size="small" empty-text="暂无同步记录，点击「立即同步」生成">
        <el-table-column label="状态" width="90">
          <template #default="{ row }"><el-tag :type="statusTag[row.status] || 'info'" size="small">{{ statusText[row.status] || row.status }}</el-tag></template>
        </el-table-column>
        <el-table-column prop="system" label="系统" width="80" />
        <el-table-column label="响应" min-width="200">
          <template #default="{ row }"><code>{{ row.responseBody || '-' }}</code></template>
        </el-table-column>
        <el-table-column label="耗时" width="90" align="center">
          <template #default="{ row }">{{ row.durationMs }}ms</template>
        </el-table-column>
        <el-table-column label="重试" width="70" align="center">
          <template #default="{ row }">{{ row.retryCount }}</template>
        </el-table-column>
        <el-table-column label="执行时间" width="160">
          <template #default="{ row }">{{ (row.executedTime || '').replace('T', ' ').slice(0, 19) }}</template>
        </el-table-column>
        <el-table-column label="操作" width="90" fixed="right">
          <template #default="{ row }">
            <el-button v-if="row.status === 'Failed'" link type="warning" size="small" @click="doSync(row, true)">重试</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:20px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.ep-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin-bottom:18px}
.ep-card{background:var(--tm-panel);border:1px solid var(--tm-border);border-radius:var(--tm-radius);padding:16px;transition:.2s}
.ep-card:hover{border-color:var(--tm-border-strong);box-shadow:var(--tm-glow)}
.ep-head{display:flex;align-items:center;gap:10px;margin-bottom:12px}
.ep-icon{width:38px;height:38px;border-radius:10px;display:flex;align-items:center;justify-content:center;background:rgba(0,230,118,.1);color:var(--tm-primary);font-size:18px;flex-shrink:0}
.ep-name{color:var(--tm-text);font-size:14px;font-weight:600}
.ep-system{color:var(--tm-text-muted);font-size:11px;margin-top:2px}
.ep-url{color:var(--tm-info);font-size:11px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;margin-bottom:8px}
.ep-meta{display:flex;flex-direction:column;gap:3px;color:var(--tm-text-sub);font-size:11px;margin-bottom:10px}
.ep-tags{display:flex;gap:6px;margin-bottom:12px}
.ep-actions{display:flex;justify-content:flex-end}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
code{color:var(--tm-accent);font-size:11px}
@media(max-width:1200px){.ep-grid{grid-template-columns:repeat(2,1fr)}}
</style>
