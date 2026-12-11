<script setup>
import { ref, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { api } from '../api'

const loading = ref(false)
const pool = ref([])
const orderId = ref('')
const weights = ref({ weightCost: 0.4, weightTime: 0.3, weightReliability: 0.3 })
const suggestion = ref(null)
const history = ref([])
const key = ref('')

async function load() {
  loading.value = true
  try {
    const [p, h] = await Promise.all([api.pool({ size: 100 }), api.scheduleSuggestions()])
    pool.value = p?.items || []
    history.value = h || []
    if (!orderId.value && pool.value.length) orderId.value = pool.value[0].id
  } catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}

async function doSuggest() {
  if (!orderId.value) return ElMessage.warning('请先选择待调度订单')
  loading.value = true
  try {
    key.value = key.value || ('sug-' + Date.now())
    suggestion.value = await api.scheduleSuggest({ orderId: orderId.value, ...weights.value }, key.value)
    ElMessage.success(`已生成 ${suggestion.value.candidates?.length || 0} 个候选方案`)
    await load()
  } catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}

async function adopt(row) {
  if (!suggestion.value) return
  try {
    await ElMessageBox.confirm(`确认采纳 ${row.carrierName}（${row.plateNo}，评分 ${row.score}）并派车？`, '采纳确认', { type: 'warning' })
    const aKey = 'adopt-' + Date.now()
    await api.scheduleAdopt(suggestion.value.id, {
      carrierId: row.carrierId, vehicleId: row.vehicleId,
      plannedArrivalTime: new Date(Date.now() + 86400000).toISOString(),
      idempotencyKey: aKey
    }, aKey)
    ElMessage.success('已采纳建议并生成运单')
    await load()
  } catch (e) { if (e !== 'cancel') ElMessage.error(e.message) }
}

onMounted(load)
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>智能调度建议</h2>
        <p>SCH-01~02 · 成本 / 时效 / 可靠性三目标加权，人工采纳后走既有派车状态机</p>
      </div>
    </div>

    <el-card class="panel">
      <template #header><span>生成建议</span></template>
      <div class="form-row">
        <div class="field">
          <label>待调度订单</label>
          <el-select v-model="orderId" filterable placeholder="选择订单" style="width:260px">
            <el-option v-for="o in pool" :key="o.id" :label="`${o.orderNo} · ${o.customerName}`" :value="o.id" />
          </el-select>
        </div>
        <div class="field">
          <label>权重 成本 / 时效 / 可靠性（和=1）</label>
          <div class="weights">
            <el-input-number v-model="weights.weightCost" :min="0" :max="1" :precision="2" :step="0.1" controls-position="right" style="width:100px" />
            <el-input-number v-model="weights.weightTime" :min="0" :max="1" :precision="2" :step="0.1" controls-position="right" style="width:100px" />
            <el-input-number v-model="weights.weightReliability" :min="0" :max="1" :precision="2" :step="0.1" controls-position="right" style="width:100px" />
            <span class="sum" :class="{ bad: Math.abs(weights.weightCost + weights.weightTime + weights.weightReliability - 1) > 0.001 }">
              Σ = {{ (weights.weightCost + weights.weightTime + weights.weightReliability).toFixed(2) }}
            </span>
          </div>
        </div>
        <div class="field"><label>幂等键</label><el-input v-model="key" placeholder="留空自动生成" style="width:180px" /></div>
        <el-button type="primary" @click="doSuggest">生成建议</el-button>
      </div>
    </el-card>

    <el-card v-if="suggestion" class="panel result-card">
      <template #header>
        <div class="panel-head">
          <span>{{ suggestion.suggestionNo }} · 推荐 {{ suggestion.recommended?.carrierName }} ({{ suggestion.recommended?.plateNo }})</span>
          <span class="explanation">{{ suggestion.explanation }}</span>
        </div>
      </template>
      <el-table :data="suggestion.candidates" size="small">
        <el-table-column label="排名" width="70" align="center">
          <template #default="{ $index }"><span class="rank">{{ $index + 1 }}</span></template>
        </el-table-column>
        <el-table-column prop="carrierName" label="承运商" min-width="120" />
        <el-table-column prop="plateNo" label="车辆" width="110" />
        <el-table-column label="报价" width="100"><template #default="{ row }">¥{{ row.price }}</template></el-table-column>
        <el-table-column prop="costScore" label="成本分" width="90" align="center" />
        <el-table-column prop="timeScore" label="时效分" width="90" align="center" />
        <el-table-column prop="reliabilityScore" label="可靠性分" width="100" align="center" />
        <el-table-column label="综合分" width="100" align="center">
          <template #default="{ row }"><b class="score">{{ row.score }}</b></template>
        </el-table-column>
        <el-table-column prop="reason" label="评分说明" min-width="260" />
        <el-table-column label="操作" width="90" align="center">
          <template #default="{ row }"><el-button link type="primary" @click="adopt(row)">采纳派车</el-button></template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card class="panel" style="margin-top:16px">
      <template #header><span>建议历史</span></template>
      <el-table :data="history" size="small" empty-text="暂无建议记录">
        <el-table-column prop="suggestionNo" label="建议单号" min-width="180" />
        <el-table-column prop="orderId" label="订单ID" width="220" />
        <el-table-column label="权重" width="180">
          <template #default="{ row }">{{ row.weightCost }} / {{ row.weightTime }} / {{ row.weightReliability }}</template>
        </el-table-column>
        <el-table-column label="已采纳" width="90" align="center">
          <template #default="{ row }"><span :class="row.adopted ? 'yes' : 'no'">{{ row.adopted ? '是' : '否' }}</span></template>
        </el-table-column>
        <el-table-column prop="creationTime" label="生成时间" width="180" />
      </el-table>
    </el-card>
  </div>
</template>

<style scoped>
.page-head{margin-bottom:18px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.form-row{display:flex;gap:20px;align-items:flex-end;flex-wrap:wrap}
.field{display:flex;flex-direction:column;gap:8px}
.field label{color:var(--tm-text-sub);font-size:12px}
.weights{display:flex;gap:8px;align-items:center}
.sum{font-size:12px;color:var(--tm-primary)}
.sum.bad{color:#f56c6c}
.result-card{margin-top:16px}
.panel-head{display:flex;justify-content:space-between;gap:20px;width:100%;align-items:center}
.explanation{font-size:12px;color:var(--tm-text-muted)}
.rank{color:var(--tm-primary);font-weight:700}
.score{color:var(--tm-primary);font-size:15px}
.yes{color:var(--tm-primary)}.no{color:var(--tm-text-muted)}
@media(max-width:900px){.panel-head{display:block}.explanation{display:block;margin-top:6px}}
</style>
