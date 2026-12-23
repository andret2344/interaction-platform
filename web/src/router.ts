import { createRouter, createWebHistory } from 'vue-router'
import { member, session } from './state'
import { ref } from 'vue'
import AuthView from './views/AuthView.vue'

export const unavailable = ref(false)
const routes = [
  { path: '/login', component: AuthView },
  { path: '/register', component: AuthView },
  { path: '/guest', component: () => import('./views/GuestView.vue') },
  { path: '/', component: () => import('./views/HomeView.vue') },
  { path: '/connections', component: () => import('./views/ConnectionsView.vue') },
  { path: '/interactions', component: () => import('./views/InteractionsView.vue') },
  { path: '/links', component: () => import('./views/LinksView.vue') },
  { path: '/flows', component: () => import('./views/FlowsView.vue') },
  { path: '/rewards', component: () => import('./views/RewardsView.vue') },
  { path: '/activity', component: () => import('./views/ActivityView.vue') },
  { path: '/safety', component: () => import('./views/SafetyView.vue') },
  { path: '/settings', component: () => import('./views/SettingsView.vue') },
  { path: '/:pathMatch(.*)*', redirect: '/' },
]

export const router = createRouter({ history: createWebHistory(), routes, scrollBehavior: () => ({ top: 0 }) })
let ready = false
router.beforeEach(async to => {
  if (to.path === '/guest') return
  if (!ready) {
    try {
      await session()
      ready = true
    } catch {
      unavailable.value = true
      return
    }
  }
  const publicRoute = ['/login', '/register'].includes(to.path)
  if (member.value && publicRoute) return '/'
  if (!member.value && !publicRoute) return { path: '/login', query: to.path === '/' ? {} : { next: to.path } }
})
export function destination(value: unknown) {
  return typeof value === 'string' && routes.some(r => r.path === value && !r.path.includes(':')) ? value : '/'
}
