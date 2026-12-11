<script setup>
import { ref, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api, currentUser } from '../api'

const loading = ref(false)
const orders = ref([])
const keyword = ref('')
const detail = ref(null)
const track = ref(null)
const fees = ref(null)
const formVisible = ref(false)
const key = ref('')
const form = ref({
  customerName: currentUser()?.displayName || '示例客户', goodsName: '电子产品', weight: 1, volume: 1,
  vehicleType: '厢式货车', pickupAddress: '广州市天河区', deliveryAddress: '深圳市南山区', referenceRate: 1000
})
const iso = d => new Date(d).toISOString()
function dateAt(offset, hour) {
  const d = new Date(); d.setDate(d.getDate() + offset); d.setHours(hour, 0, 0, 0); return d
}

async function load() {
  loading.value = true
  try { orders.value = await api.portalOrders({ keyword: keyword.value }) || [] }
  catch (e) { ElMessage.error(e.message) }
  finally { loading.value = false }
}

async function createOrder() {
  try {
    key.value = key.value || ('portal-' + Date.now())
    await api.portalCreateOrder({
      ...form.value,
      pickupWindowStart: iso(dateAt(1, 9)), pickupWindowEnd: iso(dateAt(1, 12)),
      deliveryWindowStart: iso(dateAt(1, 16)), deliveryWindowEnd: iso(dateAt(1, 20)),
      idempotencyKey: key.value
    }, key.value)
    ElMessage.success('下单成功，已进入待审核')
    formVisible.value = false; key.value = ''
    await load()
  } catch (e) { ElMessage.error(e.message) }
}

async function openDetail(row) {
  try {
    detail.value = await api.portalOrderDetail(row.id)
    track.value = null; fees.value = null
  } catch (e) { ElMessage.error(e.message) }
}

async function loadTrack() {
  const wb = detail.value?.waybills?.[0]
  if (!wb) return ElMessage.warning('该订单尚无关联运单')
  try { track.value = await api.portalTrack(wb.id) }
  catch (e) { ElMessage.error(e.message) }
}

async function loadFees() {
  const wb = detail.value?.waybills?.[0]
  if (!wb) return ElMessage.warning('该订单尚无关联运单')
  try { fees.value = await api.portalFees(wb.id) }
  catch (e) { ElMessage.error(e.message) }
}

onMounted(load)
</script>

<template>
  <div class="page" v-loading="loading">
    <div class="page-head">
      <div>
        <h2>客户门户</h2>
        <p>POR-01~04 · 货主自助下单、在线查单、轨迹与对账查询（仅本人数据）</p>
      </div>
      <div class="head-actions">
        <el-input v-model="keyword" placeholder="搜索订单号/货物/线路" clearable style="width:230px" @keyup.enter="load" />
        <el-button @click="load">查询</el-button>
        <el-button type="primary" @click="formVisible = true">自助下单</el-button>
      </div>
    </div>

    <el-card class="panel">
      <el-table :data="orders" size="small" empty-text="暂无本人订单">
        <el-table-column prop="orderNo" label="订单号" min-width="170" />
        <el-table-column prop="goodsName" label="货物" width="120" />
        <el-table-column prop="route" label="线路" min-width="200" />
        <el-table-column prop="status" label="状态" width="110">
          <template #default="{ row }"><span class="tag">{{ row.status }}</span></template>
        </el-table-column>
        <el-table-column prop="creationTime" label="创建时间" width="170" />
        <el-table-column label="操作" width="90" align="center">
          <template #default="{ row }"><el-button link type="primary" @click="openDetail(row)">详情</el-button></template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card v-if="detail" class="panel detail-card">
      <template #header><span>订单详情 · {{ detail.order?.orderNo }}</span></template>
      <div class="detail-cols">
        <div>
          <div class="mini-title">订单信息</div>
          <p>货物：{{ detail.order?.goodsName }} ｜ {{ detail.order?.weight }}t / {{ detail.order?.volume }}m³</p>
          <p>线路：{{ detail.order?.pickupAddress }} → {{ detail.order?.deliveryAddress }}</p>
          <p>状态：{{ detail.order?.status }} ｜ reference ¥{{ detail.order?.referenceRate }}</p>
          <div class="mini-title">关联运单</div>
          <p v-for="w in detail.waybills" :key="w.id">{{ w.waybillNo }} · {{ w.route }} · {{ w.status }}</p>
          <p v-if="!detail.waybills?.length">暂无运单</p>
        </div>
        <div class="detail-actions">
          <el-button @click="loadTrack">查询轨迹</el-button>
          <el-button @click="loadFees">查询对账</el-button>
        </div>
      </div>
      <div v-if="track" class="sub-block">
        <div class="mini-title">节点轨迹（{{ track.count }} 个节点）</div>
        <el-timeline>
          <el-timeline-item v-for="(n, i) in track.nodes" :key="i" :timestamp="n.time" placement="top">
            {{ n.node }} · {{ n.longitude }}, {{ n.latitude }} · {{ n.location || n.Node || '' }}
          </el-timeline-item>
        </el-timeline>
      </div>
      <div v-if="fees" class="sub-block">
        <div class="mini-title">费用与对账 · {{ fees.waybillNo }}</div>
        <p>费用总额（含税 9%）：<b class="amount">¥{{ fees.feeTotal }}</b></p>
        <p>对账单：{{ fees.statementNo || '暂无' }} ｜ 状态：{{ fees.statementStatus || '—' }} ｜ 区间：{{ fees.period || '—' }}</p>
      </div>
    </el-card>

    <el-dialog v-model="formVisible" title="POR-01 货主自助下单" width="560px">
      <el-form :model="form" label-width="100px">
        <el-form-item label="客户名称"><el-input v-model="form.customerName" /></el-form-item>
        <el-form-item label="货物名称"><el-input v-model="form.goodsName" /></el-form-item>
        <el-form-item label="重量 / 体积">
          <el-input-number v-model="form.weight" :min="0.1" :precision="2" style="width:150px" />
          <el-input-number v-model="form.volume" :min="0.1" :precision="2" style="width:150px;margin-left:10px" />
        </el-form-item>
        <el-form-item label="车型"><el-input v-model="form.vehicleType" /></el-form-item>
        <el-form-item label="提货地址"><el-input v-model="form.pickupAddress" /></el-form-item>
        <el-form-item label="送货地址"><el-input v-model="form.deliveryAddress" /></el-form-item>
        <el-form-item label="参考运费"><el-input-number v-model="form.referenceRate" :min="1" style="width:200px" /></el-form-item>
        <el-form-item label="幂等键"><el-input v-model="key" placeholder="留空自动生成" /></el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="formVisible = false">取消</el-button>
        <el-button type="primary" @click="createOrder">提交订单</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.page-head{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:18px;gap:14px}
.page-head h2{margin:0 0 6px;font-size:22px;color:var(--tm-text)}
.page-head p{margin:0;color:var(--tm-text-sub);font-size:13px}
.head-actions{display:flex;gap:8px}
.panel{background:var(--tm-panel);border:1px solid var(--tm-border)}
.tag{color:var(--tm-primary);background:rgba(0,230,118,.1);padding:2px 10px;border-radius:10px;font-size:12px}
.detail-card{margin-top:16px}
.detail-cols{display:grid;grid-template-columns:1fr auto;gap:20px}
.mini-title{color:var(--tm-primary);font-size:12px;font-weight:700;letter-spacing:.5px;margin:6px 0 10px}
.detail-cols p{color:var(--tm-text-sub);font-size:13px;margin:5px 0}
.detail-actions{display:flex;gap:8px;align-items:flex-start}
.sub-block{margin-top:18px;border-top:1px solid var(--tm-border);padding-top:14px}
.sub-block p{color:var(--tm-text-sub);font-size:13px}
.amount{color:var(--tm-primary);font-size:18px}
@media(max-width:900px){.page-head{display:block}.head-actions{margin-top:12px}.detail-cols{grid-template-columns:1fr}}
</style>
