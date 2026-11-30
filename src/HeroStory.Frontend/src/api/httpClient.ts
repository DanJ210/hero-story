import axios from "axios";
import type { InternalAxiosRequestConfig } from "axios";
import { useAuthStore } from "../stores/authStore";

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? "http://localhost:8080/api";
const httpClient = axios.create({ baseURL: apiBaseUrl });
const authenticationPaths = ["/auth/register", "/auth/login", "/auth/dev-login", "/auth/refresh", "/auth/logout"];
type RetryableRequestConfig = InternalAxiosRequestConfig & { _retry?: boolean };

const isAuthenticationRequest = (url: string | undefined) => {
  const path = url?.split("?")[0] ?? "";
  return authenticationPaths.some((candidate) => path.endsWith(candidate));
};

httpClient.interceptors.request.use((config) => {
  const authStore = useAuthStore();
  if (authStore.accessToken) {
    config.headers = config.headers ?? {};
    config.headers.Authorization = `Bearer ${authStore.accessToken}`;
  }
  return config;
});

httpClient.interceptors.response.use(
  (response) => response,
  async (error) => {
    const authStore = useAuthStore();
    const originalRequest = error.config as RetryableRequestConfig | undefined;

    if (error.response?.status !== 401 || !originalRequest || originalRequest._retry || isAuthenticationRequest(originalRequest.url)) {
      return Promise.reject(error);
    }

    if (!authStore.refreshToken) {
      authStore.expireSession();
      return Promise.reject(error);
    }

    originalRequest._retry = true;
    try {
      await authStore.refresh();
      originalRequest.headers.set("Authorization", `Bearer ${authStore.accessToken}`);
      return httpClient(originalRequest);
    } catch (refreshError) {
      return Promise.reject(refreshError);
    }
  }
);

export default httpClient;
