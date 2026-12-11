<script setup>
import { ref, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const loading = ref(false)
const invoices = ref([])
const statements = ref([])
const statementId = ref('')
const statusFilter = ref('')
const logs = ref([])
const selected = ref(null)

const statusColor = s => ({ Draft: '#f5c451', Issued: '#00e676', Void: '#f56c6c' }[s] || '#9aa')

async function load() {
  loading.value = true
  try {
    const [list, sts] = await Promise.all([api.invoices(statusFilter.value ? { status: statusFilter.value } : {}), api.statements()])
    invoices.value = list || []
    statements.value = sts || []
  } catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}

async function createInvoice() {
  if (!statementId.value) return ElMessage.warning('请选择已确认/已付款对账单')
  try {
    const key = 'inv-' + Date.now()
    await api.invoiceCreate({ statementId: statementId.value, idempotencyKey: key }, key)
    ElMessage.success('发票草稿已生成')
    await load()
  } catch (e) { ElMessage.error(e.message) }
}

async function action(id, type) {
  try {
    if (type === 'sync') {
      await api.invoiceSyncLedger(id, 'ledger-' + Date.now())
      ElMessage.success('已推送总账（Mock 回执）')
      await viewLogs(id)
    } else {
      await (type === 'issue' ? api.invoiceIssue(id) : api.invoiceVoid(id))
      ElMessage.success(type === 'issue' ? '发票已开具' : '发票已作废')
    }
    await load()
  } catch (e) { ElMessage.error(e.message) }
}

async function viewLogs(id) {
  selected.value = id
  try { logs.value = await api.invoiceSyncLogs(id) }
  catch (e) { ElMessage.error(e.message) }
}

onMounted(load)
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>发票与总账集成</h2>
        <p>FIN-03~04 · 对账单开票、状态流转、总账 Mock 推送与同步日志</p>
      </div>
      <div class="head-actions">
        <el-select v-model="statementId" filterable placeholder="选择对账单" style="width:220px">
          <el-option v-for="s in statements" :key="s.id" :label="`${s.statementNo} · ${s.status} · ¥${s.totalAmount}`" :value="s.id" />
        </el-select>
        <el-select v-model="statusFilter" placeholder="状态筛选" clearable style="width:130px" @change="load">
          <el-option label="草稿" value="Draft" /><el-option label="已开具" value="Issued" /><el-option label="已作废" value="Void" />
        </el-select>
        <el-button type="primary" @click="createInvoice">生成发票</el-button>
      </div>
    </div>

    <el-card class="panel">
      <el-table :data="invoices" size="small" empty-text="暂无发票（请先确认对账单）">
        <el-table-column prop="invoiceNo" label="发票号" min-width="190" />
        <el-table-column prop="carrierName" label="承运商" min-width="130" />
        <el-table-column label="金额(含税9%)" width="150">
          <template #default="{ row }"><span class="amount">¥{{ row.amount }}</span></template>
        </el-table-column>
        <el-table-column label="状态" width="100" align="center">
          <template #default="{ row }">
            <span class="status" :style="{ background: statusColor(row.status) + '22', color: statusColor(row.status) }">{{ row.status }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="issuedTime" label="开具时间" width="180" />
        <el-table-column label="操作" min-width="230">
          <template #default="{ row }">
            <el-button link type="primary" :disabled="row.status !== 'Draft'" @click="action(row.id, 'issue')">开具</el-button>
            <el-button link type="warning" :disabled="row.status === 'Void'" @click="action(row.id, 'void')">作废</el-button>
            <el-button link type="success" :disabled="row.status !== 'Issued'" @click="action(row.id, 'sync')">推送总账</el-button>
            <el-button link @click="viewLogs(row.id)">同步日志</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card v-if="selected" class="panel" style="margin-top:16px">
      <template #header><span>总账同步日志 · {{ selected }}</span></template>
      <el-table :data="logs" size="small" empty-text="暂无同步记录">
        <el-table-column prop="invoiceNo" label="发票号" min-width="180" />
        <el-table-column prop="status" label="状态" width="110" />
        <el-table-column prop="durationMs" label="耗时(ms)" width="110" align="center" />
        <el-table-column prop="executedTime" label="时间" width="180" />
        <el-table-column prop="response" label="回执" min-width="260" show-overflow-tooltip />
      </el-table>
    </el-card>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:18px;gap:14px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.head-actions{display:flex;gap:8px;flex-wrap:wrap;justify-content:flex-end}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.amount{color:var(--tm-primary);font-weight:700}
.status{padding:2px 10px;border-radius:10px;font-size:12px}
@media(max-width:1000px){.page-head{display:block}.head-actions{justify-content:flex-start;margin-top:12px}}
</style>
