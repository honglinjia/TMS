<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { api } from '../api'

const statusText = { Draft: '草稿', PendingReview: '待审核', Approved: '已审核', Cancelled: '已取消', Closed: '已关闭' }
const statusTag = { Draft: '', PendingReview: 'warn', Approved: 'green', Cancelled: 'danger', Closed: 'info' }
const query = reactive({ keyword: '', status: null, from: null, to: null, page: 1, size: 12 })
const rows = ref([]), total = ref(0), loading = ref(false)
const selected = ref([])
const drawer = ref(false), saving = ref(false)
const formRef = ref()
const form = reactive({
  customerName: '', goodsName: '', weight: 1, volume: 1, vehicleType: '厢式货车', referenceRate: 1200,
  pickupAddress: '', pickupWindow: [], deliveryAddress: '', deliveryWindow: [], idempotencyKey: ''
})
const rules = {
  customerName: [{ required: true, message: '请输入客户名称', trigger: 'blur' }],
  goodsName: [{ required: true, message: '请输入货物名称', trigger: 'blur' }],
  pickupAddress: [{ required: true, message: '请输入提货地址', trigger: 'blur' }],
  deliveryAddress: [{ required: true, message: '请输入送达地址', trigger: 'blur' }]
}

async function load() {
  loading.value = true
  try {
    const res = await api.orders({ ...query, from: query.from ? new Date(query.from).toISOString() : null, to: query.to ? new Date(query.to).toISOString() : null })
    rows.value = res.items; total.value = res.total
  } catch (e) { ElMessage.error(e.message) } finally { loading.value = false }
}
function reset() { query.keyword = ''; query.status = null; query.from = null; query.to = null; query.page = 1; load() }

async function create() {
  await formRef.value.validate()
  saving.value = true
  try {
    await api.createOrder({
      customerName: form.customerName, goodsName: form.goodsName, weight: Number(form.weight), volume: Number(form.volume),
      vehicleType: form.vehicleType, referenceRate: Number(form.referenceRate),
      pickupAddress: form.pickupAddress, pickupWindowStart: form.pickupWindow[0], pickupWindowEnd: form.pickupWindow[1],
      deliveryAddress: form.deliveryAddress, deliveryWindowStart: form.deliveryWindow[0], deliveryWindowEnd: form.deliveryWindow[1],
      idempotencyKey: form.idempotencyKey || undefined
    }, form.idempotencyKey || undefined)
    ElMessage.success('订单创建成功（草稿）· ORD-01')
    drawer.value = false; Object.assign(form, { customerName:'', goodsName:'', pickupAddress:'', deliveryAddress:'', pickupWindow:[], deliveryWindow:[], idempotencyKey:'' })
    load()
  } catch (e) { ElMessage.error(e.message) } finally { saving.value = false }
}

async function submit(row) {
  try { await api.submitOrder(row.id); ElMessage.success('已提交审核 · ORD-02'); load() } catch (e) { ElMessage.error(e.message) }
}
async function review(row, approved) {
  try {
    await api.reviewOrder(row.id, { approved, reason: approved ? undefined : '信息不完整' })
    ElMessage.success(approved ? '审核通过，已进入运单池 · ORD-02' : '已驳回至草稿'); load()
  } catch (e) { ElMessage.error(e.message) }
}
async function cancel(row) {
  try {
    const { value } = await ElMessageBox.prompt('请输入取消原因', '取消订单 · ORD-04', { inputPlaceholder: '例如：客户取消需求' })
    await api.cancelOrder(row.id, { reason: value }); ElMessage.success('订单已取消，变更已留痕'); load()
  } catch (e) { if (e !== 'cancel' && e?.message) ElMessage.error(e.message) }
}
async function batch() {
  if (!selected.value.length) return ElMessage.warning('请先选择订单')
  try {
    await ElMessageBox.confirm(`确认批量审核 ${selected.value.length} 笔订单？`, '二次确认 · ORD-05', { type: 'warning' })
    const n = await api.batchReview({ ids: selected.value.map(r => r.id), confirm: true })
    ElMessage.success(`已审核 ${n} 笔订单`); load()
  } catch (e) { if (e !== 'cancel' && e?.message) ElMessage.error(e.message) }
}
async function exportData() {
  try {
    const res = await api.get('/orders/export', { keyword: query.keyword, status: query.status })
    ElMessageBox.alert(`共 ${res.count} 条，字段：${res.fields.join(' / ')}`, '导出预览 · ORD-05', { confirmButtonText: '关闭' })
  } catch (e) { ElMessage.error(e.message) }
}
onMounted(load)
</script>

<template>
  <div>
    <div class="tech-card pad">
      <div class="section-title">订单管理 <span class="section-sub">ORD-01 ~ ORD-05 · 手工 / 批量 / API 接单</span></div>
      <div class="toolbar">
        <el-input v-model="query.keyword" placeholder="订单号 / 客户 / 货物" clearable style="width:220px" @keyup.enter="load" />
        <el-select v-model="query.status" placeholder="状态" clearable style="width:140px">
          <el-option v-for="(v,k) in statusText" :key="k" :label="v" :value="k" />
        </el-select>
        <el-date-picker v-model="query.from" type="datetime" placeholder="开始时间" value-format="x" />
        <el-date-picker v-model="query.to" type="datetime" placeholder="结束时间" value-format="x" />
        <el-button type="primary" :icon="'Search'" @click="load">查询</el-button>
        <el-button @click="reset">重置</el-button>
        <div style="flex:1" />
        <el-button :icon="'Download'" @click="exportData">导出</el-button>
        <el-button type="success" :icon="'Plus'" @click="drawer = true">新建订单</el-button>
      </div>

      <el-table :data="rows" class="tech-table" v-loading="loading" @selection-change="v => selected = v" row-key="id">
        <el-table-column type="selection" width="46" />
        <el-table-column prop="orderNo" label="订单号" width="168">
          <template #default="{ row }"><span class="mono green">{{ row.orderNo }}</span></template>
        </el-table-column>
        <el-table-column prop="customerName" label="客户" width="110" />
        <el-table-column label="货物 / 重量 / 体积" min-width="190">
          <template #default="{ row }">{{ row.goodsName }} <span class="muted mono">{{ row.weight }}t / {{ row.volume }}m³</span></template>
        </el-table-column>
        <el-table-column label="线路" min-width="230">
          <template #default="{ row }"><span class="sub">{{ row.pickupAddress }}</span> → <span class="sub">{{ row.deliveryAddress }}</span></template>
        </el-table-column>
        <el-table-column label="提货时间窗" width="170">
          <template #default="{ row }"><span class="mono muted">{{ new Date(row.pickupWindowStart).toLocaleString('zh-CN',{hour12:false,month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit'}) }}</span></template>
        </el-table-column>
        <el-table-column label="状态" width="100">
          <template #default="{ row }"><span class="tag" :class="statusTag[row.status]"><i class="dot" />{{ statusText[row.status] }}</span></template>
        </el-table-column>
        <el-table-column label="参考费率" width="110">
          <template #default="{ row }"><span class="mono">¥{{ Number(row.referenceRate).toFixed(2) }}</span></template>
        </el-table-column>
        <el-table-column label="操作" width="230" fixed="right">
          <template #default="{ row }">
            <el-button v-if="row.status==='Draft'" link type="primary" @click="submit(row)">提交审核</el-button>
            <el-button v-if="row.status==='PendingReview'" link type="success" @click="review(row,true)">通过</el-button>
            <el-button v-if="row.status==='PendingReview'" link type="warning" @click="review(row,false)">驳回</el-button>
            <el-button v-if="['Draft','PendingReview','Approved'].includes(row.status)" link type="danger" @click="cancel(row)">取消</el-button>
          </template>
        </el-table-column>
      </el-table>
      <div class="between mt16">
        <el-button :disabled="!selected.length" @click="batch">批量审核（二次确认）</el-button>
        <el-pagination background layout="total, prev, pager, next" :total="total" v-model:current-page="query.page" :page-size="query.size" @current-change="load" />
      </div>
    </div>

    <el-drawer v-model="drawer" title="创建运输订单 · ORD-01" size="560px">
      <el-form ref="formRef" :model="form" :rules="rules" label-position="top">
        <el-form-item label="客户名称" prop="customerName"><el-input v-model="form.customerName" placeholder="如：示例客户" /></el-form-item>
        <div class="two">
          <el-form-item label="货物名称" prop="goodsName"><el-input v-model="form.goodsName" placeholder="如：电子产品" /></el-form-item>
          <el-form-item label="车型要求"><el-select v-model="form.vehicleType" style="width:100%">
            <el-option v-for="v in ['厢式货车','高栏车','平板车','冷藏车']" :key="v" :label="v" :value="v" />
          </el-select></el-form-item>
        </div>
        <div class="two">
          <el-form-item label="重量（吨，3 位小数）"><el-input-number v-model="form.weight" :min="0.001" :precision="3" :step="0.1" style="width:100%" /></el-form-item>
          <el-form-item label="体积（m³，3 位小数）"><el-input-number v-model="form.volume" :min="0.001" :precision="3" :step="0.5" style="width:100%" /></el-form-item>
        </div>
        <el-form-item label="提货地址" prop="pickupAddress"><el-input v-model="form.pickupAddress" placeholder="如：广州市天河区" /></el-form-item>
        <el-form-item label="提货时间窗"><el-date-picker v-model="form.pickupWindow" type="datetimerange" range-separator="至" start-placeholder="开始" end-placeholder="结束" style="width:100%" /></el-form-item>
        <el-form-item label="送达地址" prop="deliveryAddress"><el-input v-model="form.deliveryAddress" placeholder="如：深圳市南山区" /></el-form-item>
        <el-form-item label="送达时间窗"><el-date-picker v-model="form.deliveryWindow" type="datetimerange" range-separator="至" start-placeholder="开始" end-placeholder="结束" style="width:100%" /></el-form-item>
        <div class="two">
          <el-form-item label="参考费率（元）"><el-input-number v-model="form.referenceRate" :min="0" :precision="2" style="width:100%" /></el-form-item>
          <el-form-item label="幂等键（可选）"><el-input v-model="form.idempotencyKey" placeholder="重复提交只生效一次" /></el-form-item>
        </div>
        <div class="hint">校验：必填项缺失阻断提交；重复订单（客户+货物+地址+时间窗一致）自动拦截；时间窗按 [开始, 结束) 处理。</div>
      </el-form>
      <template #footer>
        <el-button @click="drawer = false">取消</el-button>
        <el-button type="primary" :loading="saving" @click="create">提交订单</el-button>
      </template>
    </el-drawer>
  </div>
</template>

<style scoped>
.two{display:grid;grid-template-columns:1fr 1fr;gap:14px}
.hint{padding:10px 12px;background:rgba(0,230,118,.06);border-left:2px solid var(--tm-primary);color:var(--tm-text-sub);font-size:11px;line-height:1.7;border-radius:4px}
</style>
