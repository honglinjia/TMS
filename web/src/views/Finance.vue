<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { api } from '../api'

const waybills = ref([]), carriers = ref([]), statements = ref([]), loading = ref(false)
const calc = reactive({ waybillId:null, distance:260, waitingHours:0, weight:3.2, from:'广州', to:'深圳', useTiered:false })
const result = ref(null), calculated = ref(false)
const detailDialog = ref(false), detail = ref(null)
const stmtForm = reactive({ carrierId:null, periodStart:null, periodEnd:null, idempotencyKey:'' })
const stmtDialog = ref(false)
const feeName = { LineFlat:'线路包干', Weight:'重量计费', Mileage:'里程计费', Waiting:'等待费', Tiered:'阶梯价' }
const stText = { Draft:'草稿', PendingConfirm:'待确认', Disputed:'有差异', Confirmed:'已确认', Paid:'已付款' }
const stTag = { Draft:'', PendingConfirm:'warn', Disputed:'danger', Confirmed:'green', Paid:'info' }
function carrierName(id){ return carriers.value.find(c=>c.id===id)?.name || '—' }

async function load() {
  loading.value = true
  try {
    const [wb, ca, st] = await Promise.all([api.waybills(), api.carriers(), api.statements()])
    waybills.value = wb; carriers.value = ca; statements.value = st
    if (!calc.waybillId && wb.length) calc.waybillId = wb[0].id || wb[0].Id
    if (!stmtForm.carrierId && ca.length) stmtForm.carrierId = ca[0].id
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}
async function doCalc(settle = false) {
  if (!calc.waybillId) return ElMessage.warning('请选择运单')
  try {
    const payload = { ...calc, distance:Number(calc.distance), waitingHours:Number(calc.waitingHours), weight:Number(calc.weight) }
    result.value = settle ? await api.settle(payload) : await api.calculate(payload)
    calculated.value = true
    ElMessage.success(settle ? '正式计费完成，费用明细已落库 · FIN-01' : '试算完成 · FIN-02')
  } catch (e) { ElMessage.error(e.message) }
}
async function generate() {
  if (!stmtForm.carrierId || !stmtForm.periodStart || !stmtForm.periodEnd) return ElMessage.warning('请填写承运商与结算周期')
  try {
    await api.generateStatement({ ...stmtForm, periodStart:new Date(stmtForm.periodStart).toISOString(), periodEnd:new Date(stmtForm.periodEnd).toISOString() }, stmtForm.idempotencyKey || undefined)
    ElMessage.success('对账单已生成，金额与运单明细逐笔可核 · FIN-03')
    stmtDialog.value = false; load()
  } catch (e) { ElMessage.error(e.message) }
}
async function detailOf(row) {
  try { detail.value = await api.statementDetail(row.id || row.Id); detailDialog.value = true } catch (e) { ElMessage.error(e.message) }
}
async function act(row, action) {
  const id = row.id || row.Id
  try {
    if (action === 'submit') { await api.submitStatement(id); ElMessage.success('对账单已提交待确认') }
    if (action === 'confirm') { await api.confirmStatement(id); ElMessage.success('对账单已确认 · FIN-04') }
    if (action === 'paid') { await api.markPaid(id); ElMessage.success('付款状态已回写 · FIN-05') }
    if (action === 'dispute') {
      const { value } = await ElMessageBox.prompt('填写异议说明', '标记差异 · FIN-04', { inputType:'textarea' })
      await api.dispute(id, { note:value }); ElMessage.success('差异已标注并留痕')
    }
    if (action === 'resolve') {
      const { value } = await ElMessageBox.prompt('填写财务处理结果', '处理差异 · FIN-04', { inputType:'textarea' })
      await api.resolveDispute(id, { note:value }); ElMessage.success('差异处理已留痕')
    }
    load()
  } catch (e) { if (e !== 'cancel' && e?.message) ElMessage.error(e.message) }
}
onMounted(load)
</script>

<template>
  <div>
    <div class="grid2">
      <div class="tech-card pad">
        <div class="section-title">费用试算与计费 <span class="section-sub">FIN-01 / FIN-02 · 规则版本化</span></div>
        <el-form-item label="运单"><el-select v-model="calc.waybillId" style="width:100%" filterable>
          <el-option v-for="w in waybills" :key="w.id || w.Id" :label="w.waybillNo || w.WaybillNo" :value="w.id || w.Id" /></el-select></el-form-item>
        <div class="two">
          <el-form-item label="里程（km）"><el-input-number v-model="calc.distance" :min="0" :precision="1" style="width:100%" /></el-form-item>
          <el-form-item label="等待小时"><el-input-number v-model="calc.waitingHours" :min="0" :precision="2" style="width:100%" /></el-form-item>
          <el-form-item label="重量（吨）"><el-input-number v-model="calc.weight" :min="0" :precision="3" style="width:100%" /></el-form-item>
          <el-form-item label="计费方式"><el-select v-model="calc.useTiered" style="width:100%">
            <el-option label="重量单价" :value="false" /><el-option label="阶梯价" :value="true" /></el-select></el-form-item>
          <el-form-item label="起点"><el-input v-model="calc.from" /></el-form-item>
          <el-form-item label="终点"><el-input v-model="calc.to" /></el-form-item>
        </div>
        <div class="toolbar">
          <el-button type="primary" @click="doCalc(false)">试算费用</el-button>
          <el-button type="success" @click="doCalc(true)">正式计费</el-button>
        </div>
        <div v-if="calculated && result" class="calc-result">
          <div class="between"><span class="sub">费用合计</span><b class="total">¥{{ Number(result.total).toFixed(2) }}</b></div>
          <div v-for="(l,i) in result.lines" :key="i" class="fee-line">
            <div class="between"><span class="tag">{{ feeName[l.feeType] }}</span><b class="mono">¥{{ Number(l.amount).toFixed(2) }}</b></div>
            <div class="muted" style="font-size:11px;margin-top:4px">{{ l.description }}</div>
            <div class="muted mono" style="font-size:10px">规则版本 {{ l.ruleVersion }} · {{ l.taxIncluded ? '含税' : '不含税' }}</div>
          </div>
        </div>
      </div>

      <div class="tech-card pad">
        <div class="section-title">计费规则 <span class="section-sub">PRD 表 4-21 · 含税口径待财务确认</span></div>
        <div class="rule-list">
          <div><b>线路包干</b><span>固定金额，按起终点命中 · ¥1200.00（广州→深圳）</span></div>
          <div><b>重量计费</b><span>重量 × 单价 · 3.200 t × 300 元/t = ¥960.00</span></div>
          <div><b>里程计费</b><span>里程 × 单价 · 260 km × 3.5 元/km = ¥910.00</span></div>
          <div><b>等待费</b><span>等待小时 × 费率 · 2 h × 50 元/h = ¥100.00</span></div>
          <div><b>阶梯价</b><span>0–3 t：320 元/t；&gt;3 t：300 元/t</span></div>
        </div>
        <div class="hint mt16">规则命中说明会写入费用明细（RuleVersion / Description），金额按 2 位小数四舍五入，支持财务口径后续调整。</div>
      </div>
    </div>

    <div class="tech-card pad mt16">
      <div class="section-title">对账单 <span class="section-sub">FIN-03 ~ FIN-05 · 逐笔核对与差异留痕</span></div>
      <div class="toolbar"><div style="flex:1"/><el-button type="primary" :icon="'Plus'" @click="stmtDialog=true">生成对账单</el-button></div>
      <el-table :data="statements" class="tech-table" v-loading="loading">
        <el-table-column label="账单号" width="170"><template #default="{row}"><span class="mono green">{{ row.statementNo }}</span></template></el-table-column>
        <el-table-column label="承运商" width="130"><template #default="{row}">{{ carrierName(row.carrierId) }}</template></el-table-column>
        <el-table-column label="结算周期" min-width="230"><template #default="{row}"><span class="mono muted">{{ new Date(row.periodStart).toLocaleDateString('zh-CN') }} ~ {{ new Date(row.periodEnd).toLocaleDateString('zh-CN') }}</span></template></el-table-column>
        <el-table-column label="金额" width="130"><template #default="{row}"><b class="mono">¥{{ Number(row.totalAmount).toFixed(2) }}</b></template></el-table-column>
        <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag" :class="stTag[row.status]"><i class="dot" />{{ stText[row.status] }}</span></template></el-table-column>
        <el-table-column label="操作" width="290" fixed="right">
          <template #default="{row}">
            <el-button link @click="detailOf(row)">逐笔核对</el-button>
            <el-button v-if="row.status==='Draft'" link type="primary" @click="act(row,'submit')">提交确认</el-button>
            <el-button v-if="['PendingConfirm','Disputed'].includes(row.status)" link type="success" @click="act(row,'confirm')">确认</el-button>
            <el-button v-if="['PendingConfirm','Disputed'].includes(row.status)" link type="warning" @click="act(row,'dispute')">标记差异</el-button>
            <el-button v-if="row.status==='Disputed'" link type="primary" @click="act(row,'resolve')">处理差异</el-button>
            <el-button v-if="row.status==='Confirmed'" link type="success" @click="act(row,'paid')">标记付款</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <el-dialog v-model="stmtDialog" title="生成对账单 · FIN-03" width="520px">
      <el-form-item label="承运商"><el-select v-model="stmtForm.carrierId" style="width:100%"><el-option v-for="c in carriers" :key="c.id" :label="c.name" :value="c.id" /></el-select></el-form-item>
      <el-form-item label="结算周期"><el-date-picker v-model="stmtForm.periodStart" type="date" placeholder="开始日期" style="width:47%" /><span style="margin:0 8px">~</span><el-date-picker v-model="stmtForm.periodEnd" type="date" placeholder="结束日期" style="width:47%" /></el-form-item>
      <el-form-item label="幂等键（可选）"><el-input v-model="stmtForm.idempotencyKey" /></el-form-item>
      <template #footer><el-button @click="stmtDialog=false">取消</el-button><el-button type="primary" @click="generate">生成</el-button></template>
    </el-dialog>

    <el-dialog v-model="detailDialog" title="对账单逐笔核对 · FIN-03" width="760px">
      <template v-if="detail">
        <div class="between tech-card pad" style="margin-bottom:14px">
          <div><div class="muted">账单金额</div><b class="total">¥{{ Number(detail.statement.totalAmount).toFixed(2) }}</b></div>
          <div><div class="muted">明细汇总</div><b class="total">¥{{ Number(detail.checkedAmount).toFixed(2) }}</b></div>
          <span class="tag green"><i class="dot" />{{ detail.consistent ? '金额一致' : '存在差异' }}</span>
        </div>
        <el-table :data="detail.lines" class="tech-table">
          <el-table-column label="运单 ID" width="130"><template #default="{row}"><span class="mono muted">{{ String(row.waybillId).slice(0,8) }}</span></template></el-table-column>
          <el-table-column label="计费项" width="110"><template #default="{row}">{{ feeName[row.feeType] }}</template></el-table-column>
          <el-table-column prop="ruleVersion" label="规则版本" width="100" />
          <el-table-column prop="quantity" label="数量" width="90" />
          <el-table-column prop="unitPrice" label="单价" width="100" />
          <el-table-column label="金额" width="120"><template #default="{row}"><b class="mono">¥{{ Number(row.amount).toFixed(2) }}</b></template></el-table-column>
          <el-table-column prop="description" label="计费说明" min-width="200" />
        </el-table>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.grid2{display:grid;grid-template-columns:1fr 1fr;gap:16px}
@media(max-width:1100px){.grid2{grid-template-columns:1fr}}
.two{display:grid;grid-template-columns:repeat(2,1fr);gap:10px 14px}
.calc-result{margin-top:14px;padding:14px;border:1px solid var(--tm-border);border-radius:10px;background:rgba(0,230,118,.04)}
.total{font-size:20px;color:var(--tm-primary);font-family:Consolas,monospace;text-shadow:0 0 14px rgba(0,230,118,.3)}
.fee-line{margin-top:10px;padding-top:10px;border-top:1px dashed var(--tm-border);font-size:12px}
.rule-list{display:grid;gap:10px}
.rule-list>div{display:flex;flex-direction:column;gap:4px;padding:10px 12px;border-left:2px solid var(--tm-primary);background:rgba(0,230,118,.05);border-radius:0 8px 8px 0}
.rule-list b{font-size:13px}.rule-list span{font-size:11px;color:var(--tm-text-sub)}
.hint{padding:10px 12px;background:rgba(0,230,118,.06);border-left:2px solid var(--tm-primary);color:var(--tm-text-sub);font-size:11px;line-height:1.7;border-radius:4px}
</style>
