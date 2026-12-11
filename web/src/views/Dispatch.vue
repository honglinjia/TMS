<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { api } from '../api'

const statusText = { PendingDispatch:'待调度', Dispatched:'已派车', PickedUp:'已提货', InTransit:'运输中', Signed:'已签收', PodReceived:'已回单', Settled:'已结算', Exception:'异常中', Cancelled:'已取消' }
const statusTag = { PendingDispatch:'', Dispatched:'info', PickedUp:'info', InTransit:'green', Signed:'green', PodReceived:'green', Settled:'green', Exception:'danger', Cancelled:'danger' }

const pool = ref([]), poolLoading = ref(false)
const waybills = ref([]), drivers = ref([])
const dialog = ref(false), saving = ref(false)
const current = ref(null)
const strategy = ref('cost')
const recommends = ref([])
const form = reactive({ carrierId: null, vehicleId: null, driverId: null, plannedArrivalTime: null, idempotencyKey: '' })
const reassignDialog = ref(false), reassignForm = reactive({ carrierId: null, vehicleId: null, reason: '' })
const carriers = ref([]), vehicles = ref([])

async function loadPool() {
  poolLoading.value = true
  try { const r = await api.pool({}); pool.value = r.items } catch (e) { ElMessage.error(e.message) } finally { poolLoading.value = false }
}
async function loadWaybills() {
  try { waybills.value = await api.waybills() } catch (e) { ElMessage.error(e.message) }
}
async function loadMaster() {
  try {
    carriers.value = await api.carriers()
    vehicles.value = await api.vehicles()
    drivers.value = await api.drivers()
  } catch (e) { ElMessage.error(e.message) }
}
async function getRecommend(row) {
  current.value = row
  try { recommends.value = await api.recommend(row.id, strategy.value) } catch (e) { ElMessage.error(e.message) }
}
function openDispatch(row) {
  current.value = row
  Object.assign(form, { carrierId: null, vehicleId: null, driverId: null, plannedArrivalTime: row.deliveryWindowEnd, idempotencyKey: '' })
  dialog.value = true
  getRecommend(row)
}
function applyRecommend(r) {
  form.carrierId = r.carrierId; form.vehicleId = r.vehicleId
  const d = drivers.value.find(d => d.carrierId === r.carrierId); form.driverId = d?.id || null
}
function carrierName(id) { return carriers.value.find(c => c.id === id)?.name || '—' }
function vehiclePlate(id) { return vehicles.value.find(v => v.id === id)?.plateNo || '—' }

async function dispatch() {
  if (!form.carrierId || !form.vehicleId || !form.plannedArrivalTime) return ElMessage.warning('请选择承运商、车辆并填写计划到达时间')
  saving.value = true
  try {
    await api.dispatch(current.value.id, { ...form, plannedArrivalTime: new Date(form.plannedArrivalTime).toISOString() }, form.idempotencyKey || undefined)
    ElMessage.success('派车成功，已通知承运商 · DIS-03')
    dialog.value = false; loadPool(); loadWaybills()
  } catch (e) { ElMessage.error(e.message) } finally { saving.value = false }
}
async function accept(row, ok) {
  try {
    await api.accept(row.id, { accept: ok, reason: ok ? undefined : '运力暂时不可用' })
    ElMessage.success(ok ? '已接单 · DIS-05' : '已拒单，调度将收到提醒 · DIS-05'); loadWaybills()
  } catch (e) { ElMessage.error(e.message) }
}
async function reassign(row) {
  current.value = row
  Object.assign(reassignForm, { carrierId: null, vehicleId: null, reason: '' })
  reassignDialog.value = true
}
async function doReassign() {
  if (!reassignForm.carrierId || !reassignForm.vehicleId || !reassignForm.reason) return ElMessage.warning('请填写新运力与改派原因')
  try {
    await api.reassign(current.value.id, reassignForm)
    ElMessage.success('改派成功，原运单已留存变更记录 · DIS-03')
    reassignDialog.value = false; loadWaybills()
  } catch (e) { ElMessage.error(e.message) }
}
onMounted(() => { loadPool(); loadWaybills(); loadMaster() })
</script>

<template>
  <div>
    <div class="tech-card pad">
      <div class="section-title">运单池 <span class="section-sub">DIS-01 · 聚合已审核订单，按时间窗与紧急度排序</span></div>
      <el-table :data="pool" class="tech-table" v-loading="poolLoading">
        <el-table-column label="订单号" width="168"><template #default="{row}"><span class="mono green">{{ row.orderNo }}</span></template></el-table-column>
        <el-table-column prop="customerName" label="客户" width="100" />
        <el-table-column label="货物 / 重量" min-width="180"><template #default="{row}">{{ row.goodsName }} <span class="muted mono">{{ row.weight }}t</span></template></el-table-column>
        <el-table-column prop="route" label="线路" min-width="220" />
        <el-table-column prop="vehicleType" label="车型" width="100" />
        <el-table-column label="送达时间窗" width="170"><template #default="{row}"><span class="mono muted">{{ new Date(row.deliveryWindowEnd).toLocaleString('zh-CN',{hour12:false,month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit'}) }}</span></template></el-table-column>
        <el-table-column label="紧急度" width="90"><template #default="{row}"><span class="tag" :class="row.urgency==='紧急'?'danger':'green'"><i class="dot" />{{ row.urgency }}</span></template></el-table-column>
        <el-table-column label="操作" width="180" fixed="right">
          <template #default="{row}">
            <el-button link type="primary" @click="getRecommend(row)">推荐运力</el-button>
            <el-button type="primary" size="small" @click="openDispatch(row)">派车</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <div class="tech-card pad mt16">
      <div class="section-title">运单跟踪 <span class="section-sub">DIS-03 / DIS-05 · 派车、接单与改派留痕</span></div>
      <el-table :data="waybills" class="tech-table">
        <el-table-column label="运单号" width="168"><template #default="{row}"><span class="mono green">{{ row.WaybillNo || row.waybillNo }}</span></template></el-table-column>
        <el-table-column prop="route" label="线路" min-width="200" />
        <el-table-column label="承运商" width="130"><template #default="{row}">{{ carrierName(row.carrierId || row.CarrierId) }}</template></el-table-column>
        <el-table-column label="车辆" width="120"><template #default="{row}"><span class="mono">{{ vehiclePlate(row.vehicleId || row.VehicleId) }}</span></template></el-table-column>
        <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag" :class="statusTag[row.status ?? row.Status]"><i class="dot" />{{ statusText[row.status ?? row.Status] }}</span></template></el-table-column>
        <el-table-column label="计划到达" width="170"><template #default="{row}"><span class="mono muted">{{ new Date(row.plannedArrivalTime || row.PlannedArrivalTime).toLocaleString('zh-CN',{hour12:false,month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit'}) }}</span></template></el-table-column>
        <el-table-column label="操作" width="200" fixed="right">
          <template #default="{row}">
            <el-button v-if="(row.status ?? row.Status)==='Dispatched'" link type="success" @click="accept(row,true)">接单</el-button>
            <el-button v-if="(row.status ?? row.Status)==='Dispatched'" link type="warning" @click="accept(row,false)">拒单</el-button>
            <el-button v-if="['Dispatched','PickedUp','InTransit'].includes(row.status ?? row.Status)" link type="danger" @click="reassign(row)">改派</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <el-dialog v-model="dialog" title="派车 · DIS-03" width="760px">
      <div class="section-title">规则推荐 <span class="section-sub">DIS-02 · 资质→车辆→载重→时间窗→成本/时效 优先级淘汰</span></div>
      <div class="toolbar">
        <el-radio-group v-model="strategy" @change="current && getRecommend(current)">
          <el-radio-button value="cost">成本优先</el-radio-button>
          <el-radio-button value="time">时效优先</el-radio-button>
        </el-radio-group>
      </div>
      <div v-if="recommends.length" class="recs">
        <div v-for="(r,i) in recommends" :key="i" class="rec" @click="applyRecommend(r)">
          <div class="between"><b>{{ r.name }}</b><span class="tag green"><i class="dot" />准时率 {{ (r.onTimeRate*100).toFixed(1) }}%</span></div>
          <div class="mono muted">{{ r.plate }} · 预计 ¥{{ r.price }}</div>
          <div class="rec-why">{{ r.explanation }}</div>
          <div class="green" style="font-size:11px;margin-top:6px">点击选用 →</div>
        </div>
      </div>
      <div v-else class="empty-hint">暂无满足规则的候选运力，请检查承运商/车辆资质与载重</div>

      <div class="section-title mt24">派车信息</div>
      <div class="two">
        <el-form-item label="承运商"><el-select v-model="form.carrierId" style="width:100%" filterable>
          <el-option v-for="c in carriers" :key="c.id" :label="c.name" :value="c.id" /></el-select></el-form-item>
        <el-form-item label="车辆"><el-select v-model="form.vehicleId" style="width:100%" filterable>
          <el-option v-for="v in vehicles.filter(v=>!form.carrierId||v.carrierId===form.carrierId)" :key="v.id" :label="v.plateNo" :value="v.id" /></el-select></el-form-item>
      </div>
      <div class="two">
        <el-form-item label="司机（可选）"><el-select v-model="form.driverId" clearable style="width:100%">
          <el-option v-for="d in drivers.filter(d=>!form.carrierId||d.carrierId===form.carrierId)" :key="d.id" :label="d.name" :value="d.id" /></el-select></el-form-item>
        <el-form-item label="计划到达时间"><el-date-picker v-model="form.plannedArrivalTime" type="datetime" style="width:100%" /></el-form-item>
      </div>
      <el-form-item label="幂等键（可选）"><el-input v-model="form.idempotencyKey" placeholder="重复提交同一派车请求只生成一条运单" /></el-form-item>
      <template #footer>
        <el-button @click="dialog=false">取消</el-button>
        <el-button type="primary" :loading="saving" @click="dispatch">确认派车</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="reassignDialog" title="改派 · DIS-03" width="520px">
      <el-form-item label="新承运商"><el-select v-model="reassignForm.carrierId" style="width:100%">
        <el-option v-for="c in carriers.filter(c=>c.status==='Active')" :key="c.id" :label="c.name" :value="c.id" /></el-select></el-form-item>
      <el-form-item label="新车辆"><el-select v-model="reassignForm.vehicleId" style="width:100%">
        <el-option v-for="v in vehicles.filter(v=>!reassignForm.carrierId||v.carrierId===reassignForm.carrierId)" :key="v.id" :label="v.plateNo" :value="v.id" /></el-select></el-form-item>
      <el-form-item label="改派原因（必填）"><el-input v-model="reassignForm.reason" type="textarea" :rows="3" placeholder="如：原承运商车辆故障，无法继续履约" /></el-form-item>
      <template #footer><el-button @click="reassignDialog=false">取消</el-button><el-button type="primary" @click="doReassign">确认改派</el-button></template>
    </el-dialog>
  </div>
</template>

<style scoped>
.two{display:grid;grid-template-columns:1fr 1fr;gap:14px}
.recs{display:grid;grid-template-columns:repeat(3,1fr);gap:12px}
@media(max-width:1200px){.recs{grid-template-columns:repeat(2,1fr)}}
.rec{cursor:pointer;padding:14px;border:1px solid var(--tm-border);border-radius:10px;background:rgba(0,230,118,.04);transition:.2s;font-size:12px}
.rec:hover{border-color:var(--tm-primary);box-shadow:var(--tm-glow);transform:translateY(-2px)}
.rec-why{margin-top:8px;color:var(--tm-text-sub);line-height:1.6}
</style>
