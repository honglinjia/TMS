import { createRouter, createWebHashHistory } from 'vue-router'
import { currentUser } from './api'

const routes = [
  { path: '/login', component: () => import('./views/Login.vue'), meta: { public: true, title: '登录' } },
  {
    path: '/', component: () => import('./layout/AppLayout.vue'), redirect: '/dashboard',
    children: [
      { path: 'dashboard', component: () => import('./views/Dashboard.vue'), meta: { title: '运营总览', icon: 'DataLine' } },
      { path: 'orders', component: () => import('./views/Orders.vue'), meta: { title: '订单管理', icon: 'Document' } },
      { path: 'dispatch', component: () => import('./views/Dispatch.vue'), meta: { title: '调度派车', icon: 'Van' } },
      { path: 'execution', component: () => import('./views/Execution.vue'), meta: { title: '运输执行', icon: 'Location' } },
      { path: 'finance', component: () => import('./views/Finance.vue'), meta: { title: '费用结算', icon: 'Wallet' } },
      { path: 'reports', component: () => import('./views/Reports.vue'), meta: { title: '报表看板', icon: 'TrendCharts' } },
      { path: 'track', component: () => import('./views/Track.vue'), meta: { title: '轨迹预警', icon: 'WarningFilled' } },
      { path: 'integration', component: () => import('./views/Integration.vue'), meta: { title: '接口对接', icon: 'Connection' } },
      { path: 'enhance', component: () => import('./views/Enhance.vue'), meta: { title: '一期增强', icon: 'MagicStick' } },
      { path: 'performance', component: () => import('./views/Performance.vue'), meta: { title: '承运商绩效', icon: 'Medal' } },
      { path: 'portal', component: () => import('./views/Portal.vue'), meta: { title: '客户门户', icon: 'OfficeBuilding' } },
      { path: 'scheduling', component: () => import('./views/Scheduling.vue'), meta: { title: '智能调度', icon: 'Aim' } },
      { path: 'invoices', component: () => import('./views/Invoices.vue'), meta: { title: '发票与总账', icon: 'Ticket' } },
      { path: 'master', component: () => import('./views/Master.vue'), meta: { title: '基础数据', icon: 'Setting' } },
      { path: 'system', component: () => import('./views/System.vue'), meta: { title: '系统管理', icon: 'Lock' } }
    ]
  }
]

const router = createRouter({ history: createWebHashHistory(), routes })
router.beforeEach((to, from, next) => {
  if (!to.meta.public && !currentUser()) return next('/login')
  next()
})
export default router
