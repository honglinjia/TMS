<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const tab = ref('carriers')
const carriers = ref([]), vehicles = ref([]), drivers = ref([]), rules = ref([]), dicts = ref([])
const dialog = ref(false), kind = ref('carrier'), saving = ref(false)

const carrierForm = reactive({ name:'', licenseNo:'', licenseExpiry:null, contractStart:null, contractEnd:null, allowedVehicleTypes:'厢式货车', basePrice:1 })
const vehicleForm = reactive({ plateNo:'', vehicleType:'厢式货车', maxWeight:10, maxVolume:60, inspectionExpiry:null, insuranceExpiry:null, carrierId:null })
const ruleForm = reactive({ name:'', feeType:'Weight', configJson:'{"pricePerTon":300}', effectiveFrom:null, effectiveTo:null, taxIncluded:true })

const carrierName = id => carriers.value.find(c => c.id === id)?.name || '—'
const feeName = { LineFlat:'线路包干', Weight:'重量计费', Mileage:'里程计费', Waiting:'等待费', Tiered:'阶梯价' }
const cStatus = { Pending:'待准入', Active:'有效', Suspended:'暂停', Expired:'失效' }

async function load() {
  try {
    const [c,v,d,r,dict] = await Promise.all([api.carriers(), api.vehicles(), api.drivers(), api.rules(), api.dicts()])
    carriers.value = c; vehicles.value = v; drivers.value = d; rules.value = r; dicts.value = dict
  } catch (e) { ElMessage.error(e.message) }
}
function open(k) { kind.value = k; dialog.value = true }
function iso(v) { return v ? new Date(v).toISOString() : null }
async function save() {
  saving.value = true
  try {
    if (kind.value === 'carrier') await api.createCarrier({ ...carrierForm, licenseExpiry:iso(carrierForm.licenseExpiry), contractStart:iso(carrierForm.contractStart), contractEnd:iso(carrierForm.contractEnd) })
    if (kind.value === 'vehicle') await api.createVehicle({ ...vehicleForm, inspectionExpiry:iso(vehicleForm.inspectionExpiry), insuranceExpiry:iso(vehicleForm.insuranceExpiry) })
    if (kind.value === 'rule') await api.createRule({ ...ruleForm, effectiveFrom:iso(ruleForm.effectiveFrom), effectiveTo:iso(ruleForm.effectiveTo) })
    ElMessage.success('保存成功，变更已写入操作日志'); dialog.value = false; load()
  } catch (e) { ElMessage.error(e.message) } finally { saving.value = false }
}
async function setStatus(row, status) {
  try { await api.post(`/master/carriers/${row.id}/status?status=${status}`, {}); ElMessage.success('状态已更新'); load() } catch (e) { ElMessage.error(e.message) }
}
onMounted(load)
</script>

<template>
  <div class="tech-card pad">
    <div class="section-title">基础数据 <span class="section-sub">CAR-01 ~ CAR-04 · 资质、合同价格、车辆与司机</span></div>
    <el-tabs v-model="tab">
      <el-tab-pane label="承运商" name="carriers">
        <div class="toolbar"><div style="flex:1"/><el-button type="primary" :icon="'Plus'" @click="open('carrier')">新增承运商</el-button></div>
        <el-table :data="carriers" class="tech-table">
          <el-table-column prop="name" label="名称" width="150" />
          <el-table-column prop="licenseNo" label="证照号" width="130" />
          <el-table-column label="证照到期" width="150"><template #default="{row}"><span class="mono muted">{{ new Date(row.licenseExpiry).toLocaleDateString('zh-CN') }}</span></template></el-table-column>
          <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag" :class="row.status==='Active'?'green':row.status==='Expired'?'danger':'warn'"><i class="dot"/>{{ cStatus[row.status] }}</span></template></el-table-column>
          <el-table-column prop="allowedVehicleTypes" label="可承运车型" min-width="160" />
          <el-table-column label="准时率" width="100"><template #default="{row}"><span class="mono green">{{ (row.onTimeRate*100).toFixed(1) }}%</span></template></el-table-column>
          <el-table-column label="操作" width="140"><template #default="{row}">
            <el-button v-if="row.status!=='Suspended'" link type="warning" @click="setStatus(row,'Suspended')">暂停</el-button>
            <el-button v-else link type="success" @click="setStatus(row,'Active')">恢复</el-button>
          </template></el-table-column>
        </el-table>
      </el-tab-pane>

      <el-tab-pane label="车辆" name="vehicles">
        <div class="toolbar"><div style="flex:1"/><el-button type="primary" :icon="'Plus'" @click="open('vehicle')">新增车辆</el-button></div>
        <el-table :data="vehicles" class="tech-table">
          <el-table-column prop="plateNo" label="车牌" width="130"><template #default="{row}"><span class="mono green">{{ row.plateNo }}</span></template></el-table-column>
          <el-table-column prop="vehicleType" label="车型" width="120" />
          <el-table-column label="载重 / 容积" width="150"><template #default="{row}"><span class="mono">{{ row.maxWeight }}t / {{ row.maxVolume }}m³</span></template></el-table-column>
          <el-table-column prop="carrierId" label="所属承运商" width="140"><template #default="{row}">{{ carrierName(row.carrierId) }}</template></el-table-column>
          <el-table-column label="年检到期" width="140"><template #default="{row}"><span class="mono muted">{{ new Date(row.inspectionExpiry).toLocaleDateString('zh-CN') }}</span></template></el-table-column>
          <el-table-column label="保险到期" width="140"><template #default="{row}"><span class="mono muted">{{ new Date(row.insuranceExpiry).toLocaleDateString('zh-CN') }}</span></template></el-table-column>
        </el-table>
      </el-tab-pane>

      <el-tab-pane label="司机" name="drivers">
        <el-table :data="drivers" class="tech-table">
          <el-table-column prop="name" label="姓名" width="130" />
          <el-table-column prop="phone" label="手机号" width="150"><template #default="{row}"><span class="mono">{{ row.phone }}</span></template></el-table-column>
          <el-table-column label="承运商" width="150"><template #default="{row}">{{ carrierName(row.carrierId) }}</template></el-table-column>
          <el-table-column label="绑定车辆" width="150"><template #default="{row}"><span class="mono">{{ vehicles.find(v=>v.id===row.vehicleId)?.plateNo || '未绑定' }}</span></template></el-table-column>
          <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag green"><i class="dot"/>{{ row.isActive?'启用':'停用' }}</span></template></el-table-column>
        </el-table>
      </el-tab-pane>

      <el-tab-pane label="计费规则" name="rules">
        <div class="toolbar"><div style="flex:1"/><el-button type="primary" :icon="'Plus'" @click="open('rule')">新增规则版本</el-button></div>
        <el-table :data="rules" class="tech-table">
          <el-table-column prop="name" label="规则名称" min-width="180" />
          <el-table-column label="计费类型" width="120"><template #default="{row}"><span class="tag">{{ feeName[row.feeType] }}</span></template></el-table-column>
          <el-table-column label="版本" width="80"><template #default="{row}"><b class="mono green">v{{ row.version }}</b></template></el-table-column>
          <el-table-column label="生效时间" min-width="180"><template #default="{row}"><span class="mono muted">{{ new Date(row.effectiveFrom).toLocaleDateString('zh-CN') }} 起</span></template></el-table-column>
          <el-table-column prop="configJson" label="配置" min-width="260"><template #default="{row}"><span class="mono muted" style="font-size:11px">{{ row.configJson }}</span></template></el-table-column>
          <el-table-column label="状态" width="90"><template #default="{row}"><span class="tag" :class="row.isActive?'green':''">{{ row.isActive?'生效中':'已停用' }}</span></template></el-table-column>
        </el-table>
      </el-tab-pane>

      <el-tab-pane label="数据字典" name="dicts">
        <el-table :data="dicts" class="tech-table">
          <el-table-column prop="category" label="类别" width="160"><template #default="{row}"><span class="tag info">{{ row.category }}</span></template></el-table-column>
          <el-table-column prop="code" label="编码" width="160" />
          <el-table-column prop="label" label="显示名" width="160" />
          <el-table-column prop="sort" label="排序" width="90" />
        </el-table>
      </el-tab-pane>
    </el-tabs>
  </div>

  <el-dialog v-model="dialog" :title="{carrier:'新增承运商 · CAR-01',vehicle:'新增车辆 · CAR-03',rule:'新增计费规则版本 · CAR-02'}[kind]" width="560px">
    <template v-if="kind==='carrier'">
      <div class="two"><el-form-item label="名称"><el-input v-model="carrierForm.name" /></el-form-item><el-form-item label="证照号"><el-input v-model="carrierForm.licenseNo" /></el-form-item></div>
      <div class="two"><el-form-item label="证照到期"><el-date-picker v-model="carrierForm.licenseExpiry" type="date" style="width:100%" /></el-form-item><el-form-item label="基准系数"><el-input-number v-model="carrierForm.basePrice" :min="0" :precision="2" style="width:100%" /></el-form-item></div>
      <div class="two"><el-form-item label="合同开始"><el-date-picker v-model="carrierForm.contractStart" type="date" style="width:100%" /></el-form-item><el-form-item label="合同结束"><el-date-picker v-model="carrierForm.contractEnd" type="date" style="width:100%" /></el-form-item></div>
      <el-form-item label="可承运车型"><el-input v-model="carrierForm.allowedVehicleTypes" /></el-form-item>
    </template>
    <template v-else-if="kind==='vehicle'">
      <div class="two"><el-form-item label="车牌"><el-input v-model="vehicleForm.plateNo" /></el-form-item><el-form-item label="车型"><el-input v-model="vehicleForm.vehicleType" /></el-form-item></div>
      <div class="two"><el-form-item label="载重(t)"><el-input-number v-model="vehicleForm.maxWeight" :min="0" :precision="2" style="width:100%" /></el-form-item><el-form-item label="容积(m³)"><el-input-number v-model="vehicleForm.maxVolume" :min="0" :precision="2" style="width:100%" /></el-form-item></div>
      <el-form-item label="承运商"><el-select v-model="vehicleForm.carrierId" style="width:100%"><el-option v-for="c in carriers" :key="c.id" :label="c.name" :value="c.id" /></el-select></el-form-item>
      <div class="two"><el-form-item label="年检到期"><el-date-picker v-model="vehicleForm.inspectionExpiry" type="date" style="width:100%" /></el-form-item><el-form-item label="保险到期"><el-date-picker v-model="vehicleForm.insuranceExpiry" type="date" style="width:100%" /></el-form-item></div>
    </template>
    <template v-else>
      <el-form-item label="规则名称"><el-input v-model="ruleForm.name" /></el-form-item>
      <el-form-item label="计费类型"><el-select v-model="ruleForm.feeType" style="width:100%"><el-option v-for="(v,k) in feeName" :key="k" :label="v" :value="k" /></el-select></el-form-item>
      <el-form-item label="配置 JSON"><el-input v-model="ruleForm.configJson" type="textarea" :rows="3" /></el-form-item>
      <div class="two"><el-form-item label="生效日期"><el-date-picker v-model="ruleForm.effectiveFrom" type="date" style="width:100%" /></el-form-item><el-form-item label="失效日期（可选）"><el-date-picker v-model="ruleForm.effectiveTo" type="date" style="width:100%" /></el-form-item></div>
    </template>
    <template #footer><el-button @click="dialog=false">取消</el-button><el-button type="primary" :loading="saving" @click="save">保存</el-button></template>
  </el-dialog>
</template>

<style scoped>
.two{display:grid;grid-template-columns:1fr 1fr;gap:14px}
</style>
