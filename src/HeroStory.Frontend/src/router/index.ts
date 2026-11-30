import { createRouter, createWebHistory } from "vue-router";
import { useAuthStore } from "../stores/authStore";
import LoginPage from "../pages/LoginPage.vue";
import RegisterPage from "../pages/RegisterPage.vue";
import DashboardPage from "../pages/DashboardPage.vue";
import StoryWorkspacePage from "../pages/StoryWorkspacePage.vue";
import { AUTH_SESSION_EXPIRED_EVENT } from "../utils/authSession";

const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: "/login", component: LoginPage },
    { path: "/register", component: RegisterPage },
    { path: "/", component: DashboardPage, meta: { requiresAuth: true } },
    { path: "/sessions/:sessionId", component: StoryWorkspacePage, meta: { requiresAuth: true } },
    { path: "/sessions/:sessionId/scenes/:sceneId", redirect: (to) => `/sessions/${to.params.sessionId}`, meta: { requiresAuth: true } }
  ]
});

router.beforeEach((to) => {
  const authStore = useAuthStore();
  if (to.meta.requiresAuth && !authStore.isAuthenticated) return "/login";
  if ((to.path === "/login" || to.path === "/register") && authStore.isAuthenticated) return "/";
  return true;
});

window.addEventListener(AUTH_SESSION_EXPIRED_EVENT, () => {
  void router.replace({ path: "/login", query: { reason: "session-expired" } });
});

export default router;
