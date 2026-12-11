<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { api } from '../api'

const statusText = { PendingDispatch:'待调度', Dispatched:'已派车', PickedUp:'已提货', InTransit:'运输中', Signed:'已签收', PodReceived:'已回单', Settled:'已结算', Exception:'异常中', Cancelled:'已取消' }
const statusTag = { Dispatched:'info', PickedUp:'info', InTransit:'green', Signed:'green', PodReceived:'green', Settled:'green', Exception:'danger', Cancelled:'danger' }
const waybills = ref([]), tickets = ref([]), loading = ref(false)
const tab = ref('all')
const opDialog = ref(false), current = ref(null), op = ref('node')
const nodeForm = reactive({ nodeType:'Departure', occurTime:null, locationText:'', longitude:null, latitude:null, remark:'', idempotencyKey:'', isMakeup:false })
const signForm = reactive({ signer:'', signTime:null, remark:'' })
const podForm = reactive({ fileName:'', contentType:'image/jpeg', size:1024, storagePath:'', idempotencyKey:'' })
const exForm = reactive({ exceptionType:'Delay', description:'', delayHours:0, locationText:'', longitude:null, latitude:null })
const trackDialog = ref(false), track = ref([])

const nodeTypes = [['Pickup','提货'],['Departure','出发'],['Transit','中转'],['Arrival','到达'],['Signed','签收']]
const exTypes = [['Delay','延误'],['Deviation','偏航'],['CargoDamage','货损'],['Rejection','拒收'],['VehicleFailure','车辆故障']]
const exText = Object.fromEntries(exTypes)
const exStatusText = { Pending:'待处理', Processing:'处理中', Closed:'已关闭', Escalated:'已升级' }
const exStatusTag = { Pending:'warn', Processing:'info', Closed:'green', Escalated:'danger' }
const levelText = { P1:'P1 轻微', P2:'P2 一般', P3:'P3 严重' }

async function load() {
  loading.value = true
  try {
    const [wb, tk] = await Promise.all([api.waybills(), api.exceptions()])
    waybills.value = wb; tickets.value = tk
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}
const filtered = () => tab.value === 'all' ? waybills.value : waybills.value.filter(w => (w.status ?? w.Status) === tab.value)

function open(row, type) {
  current.value = row; op.value = type
  Object.assign(nodeForm, { nodeType:'Departure', occurTime:new Date(), locationText:'', longitude:null, latitude:null, remark:'', idempotencyKey:'', isMakeup:false })
  Object.assign(signForm, { signer:'', signTime:new Date(), remark:'' })
  Object.assign(podForm, { fileName:'', contentType:'image/jpeg', size:1024, storagePath:'', idempotencyKey:'' })
  Object.assign(exForm, { exceptionType:'Delay', description:'', delayHours:0, locationText:'', longitude:null, latitude:null })
  opDialog.value = true
}
const wid = () => current.value?.id || current.value?.Id

async function doOp() {
  const id = wid()
  try {
    if (op.value === 'pickup') {
      await api.pickup(id, { ...nodeForm, nodeType:'Pickup', occurTime:new Date(nodeForm.occurTime).toISOString() }, nodeForm.idempotencyKey || undefined)
      ElMessage.success('提货签到成功 · EXE-01')
    } else if (op.value === 'node') {
      await api.node(id, { ...nodeForm, occurTime:new Date(nodeForm.occurTime).toISOString() }, nodeForm.idempotencyKey || undefined)
      ElMessage.success('节点上报成功 · EXE-02')
    } else if (op.value === 'sign') {
      await api.sign(id, { ...signForm, signTime:new Date(signForm.signTime).toISOString() })
      ElMessage.success('签收成功 · EXE-03')
    } else if (op.value === 'pod') {
      await api.pod(id, podForm, podForm.idempotencyKey || undefined)
      ElMessage.success('回单已上传，运单进入已回单 · EXE-03')
    } else if (op.value === 'exception') {
      await api.reportException(id, exForm, exForm.idempotencyKey || undefined)
      ElMessage.success('异常已上报，工单自动生成并指派 · EXE-04')
    }
    opDialog.value = false; load()
  } catch (e) { ElMessage.error(e.message) }
}

async function assign(row) {
  try {
    const { value } = await ElMessageBox.prompt('输入处理人（如：调度主管）', '指派处理人 · EXE-05', { inputValue: row.assignee || row.Assignee || '调度主管' })
    await api.assign(row.id || row.Id, { assignee: value, responseHours: 1, closeHours: 12 })
    ElMessage.success('已指派'); load()
  } catch (e) { if (e !== 'cancel' && e?.message) ElMessage.error(e.message) }
}
async function close(row) {
  try {
    const { value } = await ElMessageBox.prompt('填写处理措施（关闭前必填）', '关闭异常工单 · EXE-05', { inputType:'textarea' })
    await api.closeTicket(row.id || row.Id, { measures: value, result: '已处理完成' })
    ElMessage.success('异常已关闭，运单恢复在途'); load()
  } catch (e) { if (e !== 'cancel' && e?.message) ElMessage.error(e.message) }
}
async function escalate() {
  try { const n = await api.escalate(); ElMessage.success(n ? `已升级 ${n} 个超时工单 · EXE-05` : '暂无超时工单') } catch (e) { ElMessage.error(e.message) }
}
async function showTrack(row) {
  try { track.value = await api.track(row.id || row.Id); trackDialog.value = true } catch (e) { ElMessage.error(e.message) }
}
onMounted(load)
</script>

<template>
  <div>
    <div class="tech-card pad">
      <div class="section-title">运输执行 <span class="section-sub">EXE-01 ~ EXE-05 · 提货 / 节点 / 签收 / 回单 / 异常</span></div>
      <el-tabs v-model="tab" @tab-change="load">
        <el-tab-pane label="全部运单" name="all" />
        <el-tab-pane label="已派车" name="Dispatched" />
        <el-tab-pane label="运输中" name="InTransit" />
        <el-tab-pane label="已签收" name="Signed" />
        <el-tab-pane label="异常中" name="Exception" />
      </el-tabs>
      <el-table :data="filtered()" class="tech-table" v-loading="loading">
        <el-table-column label="运单号" width="165"><template #default="{row}"><span class="mono green">{{ row.waybillNo || row.WaybillNo }}</span></template></el-table-column>
        <el-table-column prop="route" label="线路" min-width="190" />
        <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag" :class="statusTag[row.status ?? row.Status]"><i class="dot" />{{ statusText[row.status ?? row.Status] }}</span></template></el-table-column>
        <el-table-column label="提货时间" width="165"><template #default="{row}"><span class="mono muted">{{ row.pickedUpTime || row.PickedUpTime ? new Date(row.pickedUpTime || row.PickedUpTime).toLocaleString('zh-CN',{hour12:false}) : '—' }}</span></template></el-table-column>
        <el-table-column label="签收时间" width="165"><template #default="{row}"><span class="mono muted">{{ row.signedTime || row.SignedTime ? new Date(row.signedTime || row.SignedTime).toLocaleString('zh-CN',{hour12:false}) : '—' }}</span></template></el-table-column>
        <el-table-column label="操作" width="330" fixed="right">
          <template #default="{row}">
            <el-button v-if="(row.status ?? row.Status)==='Dispatched'" link type="primary" @click="open(row,'pickup')">提货签到</el-button>
            <el-button v-if="['PickedUp','InTransit'].includes(row.status ?? row.Status)" link type="primary" @click="open(row,'node')">上报节点</el-button>
            <el-button v-if="['InTransit','PickedUp'].includes(row.status ?? row.Status)" link type="success" @click="open(row,'sign')">签收</el-button>
            <el-button v-if="(row.status ?? row.Status)==='Signed'" link type="success" @click="open(row,'pod')">上传回单</el-button>
            <el-button v-if="['Dispatched','PickedUp','InTransit','Exception'].includes(row.status ?? row.Status)" link type="danger" @click="open(row,'exception')">上报异常</el-button>
            <el-button link @click="showTrack(row)">轨迹</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <div class="tech-card pad mt16">
      <div class="section-title">异常工单 <span class="section-sub">EXE-05 · 超时自动升级（P1 24h / P2 12h / P3 4h）</span></div>
      <div class="toolbar"><el-button type="warning" :icon="'Warning'" @click="escalate">执行超时升级</el-button></div>
      <el-table :data="tickets" class="tech-table">
        <el-table-column label="工单号" width="165"><template #default="{row}"><span class="mono">{{ row.ticketNo || row.TicketNo }}</span></template></el-table-column>
        <el-table-column label="异常类型" width="110"><template #default="{row}">{{ exText[row.exceptionType ?? row.ExceptionType] || row.exceptionType }}</template></el-table-column>
        <el-table-column label="级别" width="100"><template #default="{row}"><span class="tag" :class="(row.level ?? row.Level)==='P3'?'danger':(row.level ?? row.Level)==='P2'?'warn':'info'">{{ levelText[row.level ?? row.Level] }}</span></template></el-table-column>
        <el-table-column prop="description" label="描述" min-width="200" />
        <el-table-column label="责任人" width="110"><template #default="{row}">{{ row.assignee || row.Assignee || '—' }}</template></el-table-column>
        <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag" :class="exStatusTag[row.status ?? row.Status]"><i class="dot" />{{ exStatusText[row.status ?? row.Status] }}</span></template></el-table-column>
        <el-table-column label="操作" width="160" fixed="right">
          <template #default="{row}">
            <el-button v-if="['Pending','Escalated'].includes(row.status ?? row.Status)" link type="primary" @click="assign(row)">指派</el-button>
            <el-button v-if="['Processing','Escalated'].includes(row.status ?? row.Status)" link type="success" @click="close(row)">关闭</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <el-dialog v-model="opDialog" :title="{pickup:'提货签到 · EXE-01',node:'在途节点上报 · EXE-02',sign:'签收确认 · EXE-03',pod:'上传回单 · EXE-03',exception:'异常上报 · EXE-04'}[op]" width="560px">
      <template v-if="op==='pickup' || op==='node'">
        <el-form-item label="节点类型"><el-select v-model="nodeForm.nodeType" style="width:100%" :disabled="op==='pickup'">
          <el-option v-for="[v,l] in nodeTypes" :key="v" :label="l" :value="v" /></el-select></el-form-item>
        <el-form-item label="发生时间"><el-date-picker v-model="nodeForm.occurTime" type="datetime" style="width:100%" /></el-form-item>
        <el-form-item label="位置（必填）"><el-input v-model="nodeForm.locationText" placeholder="如：广州市天河区 · 仓库门口" /></el-form-item>
        <div class="two">
          <el-form-item label="经度"><el-input-number v-model="nodeForm.longitude" :precision="6" style="width:100%" /></el-form-item>
          <el-form-item label="纬度"><el-input-number v-model="nodeForm.latitude" :precision="6" style="width:100%" /></el-form-item>
        </div>
        <el-form-item label="备注"><el-input v-model="nodeForm.remark" /></el-form-item>
        <el-form-item label="幂等键（离线补传时用）"><el-input v-model="nodeForm.idempotencyKey" placeholder="同一键重复提交只生效一次" /></el-form-item>
        <el-checkbox v-model="nodeForm.isMakeup">离线补传</el-checkbox>
      </template>
      <template v-else-if="op==='sign'">
        <el-form-item label="签收人"><el-input v-model="signForm.signer" placeholder="收货方签收人姓名" /></el-form-item>
        <el-form-item label="签收时间"><el-date-picker v-model="signForm.signTime" type="datetime" style="width:100%" /></el-form-item>
        <el-form-item label="备注"><el-input v-model="signForm.remark" /></el-form-item>
      </template>
      <template v-else-if="op==='pod'">
        <el-form-item label="回单文件名"><el-input v-model="podForm.fileName" placeholder="pod-001.jpg" /></el-form-item>
        <div class="two">
          <el-form-item label="类型"><el-select v-model="podForm.contentType" style="width:100%"><el-option label="JPG" value="image/jpeg" /><el-option label="PNG" value="image/png" /><el-option label="PDF" value="application/pdf" /></el-select></el-form-item>
          <el-form-item label="大小（字节）"><el-input-number v-model="podForm.size" :min="1" style="width:100%" /></el-form-item>
        </div>
        <el-form-item label="存储路径"><el-input v-model="podForm.storagePath" placeholder="附件服务返回的存储路径" /></el-form-item>
        <div class="hint">附件规范：JPG / PNG / PDF，单文件 ≤10 MB，单运单 ≤10 个。</div>
      </template>
      <template v-else>
        <el-form-item label="异常类型"><el-select v-model="exForm.exceptionType" style="width:100%"><el-option v-for="[v,l] in exTypes" :key="v" :label="l" :value="v" /></el-select></el-form-item>
        <el-form-item label="描述"><el-input v-model="exForm.description" type="textarea" :rows="3" placeholder="发生了什么，当前影响是什么" /></el-form-item>
        <div class="two">
          <el-form-item label="延误小时数"><el-input-number v-model="exForm.delayHours" :min="0" :precision="1" style="width:100%" /></el-form-item>
          <el-form-item label="位置"><el-input v-model="exForm.locationText" /></el-form-item>
        </div>
        <div class="hint">系统按类型与延误时长自动分级（P1/P2/P3）并指派责任人，超时自动升级。</div>
      </template>
      <template #footer><el-button @click="opDialog=false">取消</el-button><el-button type="primary" @click="doOp">确认提交</el-button></template>
    </el-dialog>

    <el-dialog v-model="trackDialog" title="运输轨迹 · TRK-01 / TRK-05" width="640px">
      <div class="map-placeholder">
        <div class="map-grid" />
        <div class="map-center"><el-icon><Location /></el-icon><b>天地图轨迹回放</b><span>Key 经服务端代理，前端仅占位</span></div>
      </div>
      <el-timeline v-if="track.length" style="margin-top:18px">
        <el-timeline-item v-for="(t,i) in track" :key="i" :timestamp="new Date(t.occurTime).toLocaleString('zh-CN',{hour12:false})" placement="top" :color="i===track.length-1?'#00e676':'#0b5e3a'">
          <b>{{ t.nodeName }}</b> · {{ t.locationText }} <span class="muted mono" v-if="t.longitude">{{ t.longitude }}, {{ t.latitude }}</span>
        </el-timeline-item>
      </el-timeline>
      <div v-else class="empty-hint">暂无节点轨迹</div>
    </el-dialog>
  </div>
</template>

<style scoped>
.two{display:grid;grid-template-columns:1fr 1fr;gap:14px}
.hint{padding:10px 12px;background:rgba(0,230,118,.06);border-left:2px solid var(--tm-primary);color:var(--tm-text-sub);font-size:11px;line-height:1.7;border-radius:4px}
.map-placeholder{height:200px;position:relative;overflow:hidden;border:1px solid var(--tm-border);border-radius:12px;background:radial-gradient(circle at 50% 50%,rgba(0,230,118,.09),transparent 70%)}
.map-grid{position:absolute;inset:0;background-image:linear-gradient(rgba(0,230,118,.07) 1px,transparent 1px),linear-gradient(90deg,rgba(0,230,118,.07) 1px,transparent 1px);background-size:28px 28px}
.map-center{position:absolute;inset:0;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:6px;color:var(--tm-text-sub)}
.map-center .el-icon{font-size:30px;color:var(--tm-primary)}.map-center b{color:var(--tm-text)}.map-center span{font-size:11px;color:var(--tm-text-muted)}
</style>
