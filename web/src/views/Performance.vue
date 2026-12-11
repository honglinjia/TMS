<script setup>
import { ref, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const loading = ref(false)
const rows = ref([])
const rules = ref(null)
const range = ref([])
const sortBy = ref('score')
const detail = ref(null)

const gradeColor = g => ({ A: '#00e676', B: '#7dd3a0', C: '#f5c451', D: '#f56c6c' }[g] || '#9aa')

function query() {
  const q = { sortBy: sortBy.value, desc: true }
  if (range.value?.length === 2) {
    q.from = new Date(range.value[0]).toISOString()
    q.to = new Date(range.value[1]).toISOString()
  }
  return q
}

async function load() {
  loading.value = true
  try { rows.value = await api.performanceRanking(query()) || [] }
  catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}

async function recalc() {
  loading.value = true
  try {
    const q = query()
    await api.performanceCalculate({ from: q.from, to: q.to })
    await load()
    ElMessage.success('已按 v2.0 口径重算并保存评分快照')
  } catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}

async function explain(row) {
  try {
    const q = query()
    detail.value = await api.performanceExplain(row.carrierId, { from: q.from, to: q.to })
  } catch (e) { ElMessage.error(e.message) }
}

async function exportCsv() {
  try {
    const res = await api.performanceExport(query())
    const blob = new Blob(['\uFEFF' + res.content], { type: res.contentType || 'text/csv' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a'); a.href = url; a.download = res.fileName; a.click()
    URL.revokeObjectURL(url)
    ElMessage.success('已导出 ' + res.fileName)
  } catch (e) { ElMessage.error(e.message) }
}

onMounted(async () => {
  try { rules.value = await api.performanceRules() } catch { /* ignore */ }
  await load()
})
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>承运商绩效排名</h2>
        <p>CAR-05 / RPT-04 · 准时率 40% + 异常 30% + 回单及时 30%，评分口径可解释、可导出</p>
      </div>
      <div class="head-actions">
        <el-date-picker v-model="range" type="daterange" range-separator="至" start-placeholder="开始" end-placeholder="结束" value-format="YYYY-MM-DD" style="width:250px" />
        <el-select v-model="sortBy" size="default" style="width:130px" @change="load">
          <el-option label="综合评分" value="score" />
          <el-option label="准时率" value="onTimeRate" />
          <el-option label="异常率" value="exceptionRate" />
          <el-option label="回单及时率" value="podTimelyRate" />
        </el-select>
        <el-button @click="load">查询</el-button>
        <el-button type="primary" @click="recalc">重算快照</el-button>
        <el-button @click="exportCsv">导出 CSV</el-button>
      </div>
    </div>

    <div v-if="rules" class="rule-bar">
      <span class="rule-title">评分口径 v2.0</span>
      <span>准时率 × {{ rules.weightOnTime }}</span>
      <span>异常率(100−) × {{ rules.weightException }}</span>
      <span>回单及时 × {{ rules.weightPod }}</span>
      <span>等级 A≥{{ rules.gradeA }} / B≥{{ rules.gradeB }} / C≥{{ rules.gradeC }}</span>
      <span>回单及时窗口 {{ rules.podTimelyHours }}h</span>
    </div>

    <el-card class="panel">
      <el-table :data="rows" size="small" empty-text="暂无评分数据，可点击「重算快照」生成">
        <el-table-column label="排名" width="70" align="center">
          <template #default="{ $index }"><span class="rank">{{ $index + 1 }}</span></template>
        </el-table-column>
        <el-table-column prop="carrierName" label="承运商" min-width="130" />
        <el-table-column prop="waybillCount" label="运单量" width="90" align="center" />
        <el-table-column prop="onTimeRate" label="准时率(%)" width="100" align="center" />
        <el-table-column prop="exceptionRate" label="异常率(%)" width="100" align="center" />
        <el-table-column prop="podTimelyRate" label="回单及时率(%)" width="120" align="center" />
        <el-table-column label="综合评分" width="110" align="center">
          <template #default="{ row }"><span class="score" :style="{ color: gradeColor(row.grade) }">{{ row.score }}</span></template>
        </el-table-column>
        <el-table-column label="等级" width="80" align="center">
          <template #default="{ row }"><span class="grade" :style="{ background: gradeColor(row.grade) + '22', color: gradeColor(row.grade) }">{{ row.grade }}</span></template>
        </el-table-column>
        <el-table-column label="操作" width="90" align="center">
          <template #default="{ row }"><el-button link type="primary" @click="explain(row)">口径解释</el-button></template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card v-if="detail" class="panel explain-card">
      <template #header><span>{{ detail.carrierName }} · 评分明细（可解释）</span></template>
      <div class="explain-text">{{ detail.explanation }}</div>
      <div class="explain-grid">
        <div><span>准时率得分</span><b>{{ detail.onTimeRate }}% × 40%</b></div>
        <div><span>异常率得分</span><b>(100−{{ detail.exceptionRate }})% × 30%</b></div>
        <div><span>回单及时得分</span><b>{{ detail.podTimelyRate }}% × 30%</b></div>
        <div><span>综合评分</span><b :style="{ color: gradeColor(detail.grade) }">{{ detail.score }} · {{ detail.grade }}</b></div>
      </div>
    </el-card>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:18px;gap:14px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.head-actions{display:flex;gap:8px;flex-wrap:wrap;justify-content:flex-end}
.rule-bar{display:flex;gap:18px;flex-wrap:wrap;align-items:center;background:var(--tm-panel);border:1px solid var(--tm-border);
  border-radius:var(--tm-radius);padding:12px 16px;margin-bottom:16px;font-size:12px;color:var(--tm-text-sub)}
.rule-title{color:var(--tm-primary);font-weight:700;letter-spacing:.5px}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.rank{font-weight:700;color:var(--tm-primary)}
.score{font-size:16px;font-weight:750}
.grade{padding:2px 10px;border-radius:10px;font-weight:700}
.explain-card{margin-top:16px}
.explain-text{color:var(--tm-text);font-size:13px;line-height:1.8;margin-bottom:14px}
.explain-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:12px}
.explain-grid div{background:rgba(0,230,118,.05);border:1px solid var(--tm-border);border-radius:8px;padding:12px;display:flex;flex-direction:column;gap:6px}
.explain-grid span{color:var(--tm-text-muted);font-size:12px}
.explain-grid b{color:var(--tm-text);font-size:14px}
@media(max-width:1100px){.page-head{display:block}.head-actions{justify-content:flex-start;margin-top:12px}.explain-grid{grid-template-columns:repeat(2,1fr)}}
</style>
