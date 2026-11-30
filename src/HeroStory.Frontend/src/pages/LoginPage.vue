<template>
  <section>
    <h1>Login</h1>
    <p v-if="sessionExpired" class="auth-notice" role="status">Your session expired. Please sign in again to continue.</p>
    <form @submit.prevent="handleLogin">
      <input v-model="email" type="email" placeholder="Email" />
      <input v-model="password" type="password" placeholder="Password" />
      <button type="submit">Login</button>
    </form>
    <button v-if="developmentAuthEnabled" type="button" :disabled="authStore.loading" @click="handleDevelopmentLogin">
      Continue as development user
    </button>
    <p><RouterLink to="/register">Create an account</RouterLink></p>
  </section>
</template>

<script setup lang="ts">
import { computed, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import { useAuthStore } from "../stores/authStore";
const router = useRouter();
const route = useRoute();
const authStore = useAuthStore();
const developmentAuthEnabled = import.meta.env.VITE_DEV_AUTH_ENABLED === "true";
const sessionExpired = computed(() => route.query.reason === "session-expired");
const email = ref("");
const password = ref("");
const handleLogin = async () => { await authStore.login(email.value, password.value); await router.push("/"); };
const handleDevelopmentLogin = async () => { await authStore.developmentLogin(); await router.push("/"); };
</script>

<style scoped>
.auth-notice { padding: 10px 12px; border: 1px solid #c68c35; border-radius: 6px; background: #fff4dd; color: #6c4310; max-width: 520px; }
</style>
