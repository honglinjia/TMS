<script setup>
import { ref, reactive, onMounted } from 'vue'
import { ElMessage } from 'element-plus'
import { api } from '../api'

const tab = ref('users')
const users = ref([]), orgs = ref([]), logs = ref([]), total = ref(0)
const logQuery = reactive({ objectType:'', operatorName:'', from:null, to:null, page:1, size:20 })
const dialog = ref(false)
const form = reactive({ userName:'', displayName:'', password:'123456', role:'Dispatcher', organizationId:null })
const roleText = { Admin:'系统管理员', Dispatcher:'调度员', Customer:'货主客服', Carrier:'承运商', Driver:'司机', Finance:'财务' }
const matrix = [
  ['创建与审核订单','可','否','否','否','否','可'],
  ['查看运单池与派车','否','可','否','否','否','可'],
  ['接单与上报节点','否','可','可','可','否','可'],
  ['上报与处理异常','可','可','可','可','否','可'],
  ['查看与确认对账单','否','否','可','否','可','可'],
  ['配置权限与参数','否','否','否','否','否','可']
]

async function load() {
  try {
    const [u,o] = await Promise.all([api.users(), api.list('organizations')])
    users.value = u; orgs.value = o
  } catch (e) { ElMessage.error(e.message) }
}
async function loadLogs() {
  try {
    const r = await api.logs({ ...logQuery, from: logQuery.from ? new Date(logQuery.from).toISOString() : null, to: logQuery.to ? new Date(logQuery.to).toISOString() : null })
    logs.value = r.items; total.value = r.total
  } catch (e) { ElMessage.error(e.message) }
}
async function createUser() {
  try { await api.createUser(form); ElMessage.success('用户已创建，权限按角色 + 数据范围生效 · SYS-02'); dialog.value = false; load() } catch (e) { ElMessage.error(e.message) }
}
async function toggle(u, active) {
  try { await api.post(`/master/users/${u.id}/active?active=${active}`, {}); ElMessage.success(active?'已启用':'已停用'); load() } catch (e) { ElMessage.error(e.message) }
}
onMounted(() => { load(); loadLogs() })
</script>

<template>
  <div class="tech-card pad">
    <div class="section-title">系统管理 <span class="section-sub">SYS-01 ~ SYS-04 · 组织 / 角色 / 字典 / 日志</span></div>
    <el-tabs v-model="tab">
      <el-tab-pane label="用户与角色" name="users">
        <div class="toolbar"><div style="flex:1"/><el-button type="primary" :icon="'Plus'" @click="dialog=true">新建用户</el-button></div>
        <el-table :data="users" class="tech-table">
          <el-table-column prop="userName" label="账号" width="140"><template #default="{row}"><span class="mono green">{{ row.userName }}</span></template></el-table-column>
          <el-table-column prop="displayName" label="姓名" width="140" />
          <el-table-column label="角色" width="140"><template #default="{row}"><span class="tag">{{ roleText[row.role] || row.role }}</span></template></el-table-column>
          <el-table-column label="组织" width="180"><template #default="{row}">{{ orgs.find(o=>o.id===row.organizationId)?.name || '—' }}</template></el-table-column>
          <el-table-column label="状态" width="100"><template #default="{row}"><span class="tag" :class="row.isActive?'green':'danger'"><i class="dot"/>{{ row.isActive?'启用':'停用' }}</span></template></el-table-column>
          <el-table-column label="操作" width="120"><template #default="{row}"><el-button link :type="row.isActive?'danger':'success'" @click="toggle(u=row, !row.isActive)">{{ row.isActive?'停用':'启用' }}</el-button></template></el-table-column>
        </el-table>
      </el-tab-pane>

      <el-tab-pane label="角色权限矩阵" name="matrix">
        <el-table :data="matrix" class="tech-table">
          <el-table-column label="功能" prop="0" min-width="200"><template #default="{row}"><b>{{ row[0] }}</b></template></el-table-column>
          <el-table-column label="客服" width="100"><template #default="{row}"><span class="tag" :class="row[1]==='可'?'green':''">{{ row[1] }}</span></template></el-table-column>
          <el-table-column label="调度" width="100"><template #default="{row}"><span class="tag" :class="row[2]==='可'?'green':''">{{ row[2] }}</span></template></el-table-column>
          <el-table-column label="承运商" width="100"><template #default="{row}"><span class="tag" :class="row[3]==='可'?'green':''">{{ row[3] }}</span></template></el-table-column>
          <el-table-column label="司机" width="100"><template #default="{row}"><span class="tag" :class="row[4]==='可'?'green':''">{{ row[4] }}</span></template></el-table-column>
          <el-table-column label="财务" width="100"><template #default="{row}"><span class="tag" :class="row[5]==='可'?'green':''">{{ row[5] }}</span></template></el-table-column>
          <el-table-column label="管理员" width="100"><template #default="{row}"><span class="tag" :class="row[6]==='可'?'green':''">{{ row[6] }}</span></template></el-table-column>
        </el-table>
        <div class="hint mt16">权限模型按「角色 + 组织/承运商数据范围」控制；跨范围查询返回空而非报错，越权访问写入安全日志。</div>
      </el-tab-pane>

      <el-tab-pane label="操作日志" name="logs">
        <div class="toolbar">
          <el-input v-model="logQuery.objectType" placeholder="对象类型（Order / Waybill）" clearable style="width:210px" />
          <el-input v-model="logQuery.operatorName" placeholder="操作人" clearable style="width:140px" />
          <el-date-picker v-model="logQuery.from" type="datetime" placeholder="开始时间" value-format="x" />
          <el-date-picker v-model="logQuery.to" type="datetime" placeholder="结束时间" value-format="x" />
          <el-button type="primary" :icon="'Search'" @click="loadLogs">查询</el-button>
        </div>
        <el-table :data="logs" class="tech-table">
          <el-table-column label="时间" width="170"><template #default="{row}"><span class="mono muted">{{ new Date(row.time).toLocaleString('zh-CN',{hour12:false}) }}</span></template></el-table-column>
          <el-table-column prop="objectType" label="对象" width="130"><template #default="{row}"><span class="tag info">{{ row.objectType }}</span></template></el-table-column>
          <el-table-column prop="action" label="动作" width="150" />
          <el-table-column prop="operator" label="操作人" width="120" />
          <el-table-column prop="source" label="来源端" width="90" />
          <el-table-column label="变更后" min-width="260"><template #default="{row}"><span class="mono muted" style="font-size:11px">{{ row.afterValue?.slice(0,120) }}</span></template></el-table-column>
        </el-table>
        <div class="right mt16"><el-pagination background layout="total, prev, pager, next" :total="total" v-model:current-page="logQuery.page" :page-size="logQuery.size" @current-change="loadLogs" /></div>
      </el-tab-pane>
    </el-tabs>
  </div>

  <el-dialog v-model="dialog" title="新建用户 · SYS-02" width="520px">
    <div class="two"><el-form-item label="账号"><el-input v-model="form.userName" /></el-form-item><el-form-item label="姓名"><el-input v-model="form.displayName" /></el-form-item></div>
    <div class="two"><el-form-item label="密码"><el-input v-model="form.password" /></el-form-item><el-form-item label="角色"><el-select v-model="form.role" style="width:100%"><el-option v-for="(v,k) in roleText" :key="k" :label="v" :value="k" /></el-select></el-form-item></div>
    <el-form-item label="所属组织"><el-select v-model="form.organizationId" clearable style="width:100%"><el-option v-for="o in orgs" :key="o.id" :label="o.name" :value="o.id" /></el-select></el-form-item>
    <template #footer><el-button @click="dialog=false">取消</el-button><el-button type="primary" @click="createUser">保存</el-button></template>
  </el-dialog>
</template>

<style scoped>
.two{display:grid;grid-template-columns:1fr 1fr;gap:14px}
.hint{padding:10px 12px;background:rgba(0,230,118,.06);border-left:2px solid var(--tm-primary);color:var(--tm-text-sub);font-size:11px;line-height:1.7;border-radius:4px}
</style>
