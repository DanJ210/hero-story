import { AxiosError, type AxiosAdapter, type AxiosResponse, type InternalAxiosRequestConfig } from "axios";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useAuthStore } from "../stores/authStore";
import { AUTH_SESSION_EXPIRED_EVENT } from "../utils/authSession";
import httpClient from "./httpClient";

const originalAdapter = httpClient.defaults.adapter;

const response = (config: InternalAxiosRequestConfig, data: unknown): AxiosResponse => ({
  data,
  status: 200,
  statusText: "OK",
  headers: {},
  config
});

const unauthorized = (config: InternalAxiosRequestConfig) => {
  const errorResponse: AxiosResponse = { data: {}, status: 401, statusText: "Unauthorized", headers: {}, config };
  return Promise.reject(new AxiosError("Unauthorized", "ERR_BAD_REQUEST", config, undefined, errorResponse));
};

describe("httpClient authentication", () => {
  beforeEach(() => {
    setActivePinia(createPinia());
    localStorage.clear();
  });

  afterEach(() => {
    httpClient.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  it("shares one refresh across concurrent unauthorized responses", async () => {
    const store = useAuthStore();
    store.setTokens("expired-access", "old-refresh");
    let refreshCalls = 0;

    httpClient.defaults.adapter = (async (config) => {
      if (config.url === "/auth/refresh") {
        refreshCalls++;
        return response(config, { accessToken: "new-access", refreshToken: "new-refresh", expiresAtUtc: "2026-11-29T00:00:00Z" });
      }
      if (config.headers.Authorization === "Bearer expired-access") return unauthorized(config);
      return response(config, { ok: true });
    }) as AxiosAdapter;

    const results = await Promise.all([httpClient.get("/sessions"), httpClient.get("/profile")]);

    expect(results.every((result) => result.status === 200)).toBe(true);
    expect(refreshCalls).toBe(1);
    expect(store.accessToken).toBe("new-access");
    expect(store.refreshToken).toBe("new-refresh");
  });

  it("clears an invalid session without recursively retrying refresh", async () => {
    const store = useAuthStore();
    store.setTokens("expired-access", "invalid-refresh");
    const expired = vi.fn();
    window.addEventListener(AUTH_SESSION_EXPIRED_EVENT, expired);
    let refreshCalls = 0;

    httpClient.defaults.adapter = (async (config) => {
      if (config.url === "/auth/refresh") refreshCalls++;
      return unauthorized(config);
    }) as AxiosAdapter;

    const results = await Promise.allSettled([httpClient.get("/sessions"), httpClient.get("/profile")]);
    window.removeEventListener(AUTH_SESSION_EXPIRED_EVENT, expired);

    expect(results.every((result) => result.status === "rejected")).toBe(true);
    expect(refreshCalls).toBe(1);
    expect(expired).toHaveBeenCalledOnce();
    expect(store.isAuthenticated).toBe(false);
    expect(store.refreshToken).toBe("");
  });

  it("does not refresh after rejected authentication credentials", async () => {
    const store = useAuthStore();
    store.setTokens("expired-access", "stored-refresh");
    let refreshCalls = 0;

    httpClient.defaults.adapter = (async (config) => {
      if (config.url === "/auth/refresh") refreshCalls++;
      return unauthorized(config);
    }) as AxiosAdapter;

    await expect(httpClient.post("/auth/login", { email: "hero@example.test", password: "wrong" })).rejects.toBeInstanceOf(AxiosError);
    expect(refreshCalls).toBe(0);
    expect(store.isAuthenticated).toBe(true);
  });
});
