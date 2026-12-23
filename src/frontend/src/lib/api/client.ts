"use client";

import { CSRF_HEADER, readCsrfCookie } from "@/lib/auth/csrf";
import { ApiError, problemFromResponse, restrictedPage } from "./errors";

/**
 * Browser API client. All calls go through the Next.js BFF at /api/proxy,
 * which attaches the httpOnly session cookie as a bearer token, so the access
 * token is never exposed to client-side JavaScript. State-changing calls echo
 * the CSRF cookie in a header.
 */
export const PROXY_PREFIX = "/api/proxy/v1";

export type Query = Record<string, string | number | boolean | null | undefined>;

interface ClientOptions extends Omit<RequestInit, "body"> {
  body?: unknown;
  query?: Query;
}

/** URL of an endpoint behind the BFF proxy (for plain links such as file downloads). */
export function proxyUrl(path: string, query?: Query): string {
  return buildUrl(path, query);
}

function buildUrl(path: string, query?: Query): string {
  return withQuery(`${PROXY_PREFIX}/${path.replace(/^\/+/, "")}`, query);
}

/** Adds the query parameters that have a value. */
export function withQuery(url: string, query?: Query): string {
  if (!query) return url;
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === "") continue;
    params.set(key, String(value));
  }
  const qs = params.toString();
  return qs ? `${url}?${qs}` : url;
}

export function csrfHeader(method: string | undefined): Record<string, string> {
  if (!method || method.toUpperCase() === "GET" || typeof document === "undefined") return {};
  const token = readCsrfCookie(document.cookie);
  return token ? { [CSRF_HEADER]: token } : {};
}

/** POST to one of this site's own /api/auth routes. */
export async function authPost<T>(path: string, body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method: "POST",
    credentials: "same-origin",
    headers: { "Content-Type": "application/json", Accept: "application/json", ...csrfHeader("POST") },
    body: JSON.stringify(body ?? {}),
  });
  if (!response.ok) throw new ApiError(response.status, await problemFromResponse(response));
  if (response.status === 204 || response.status === 202) return undefined as T;
  return (await response.json()) as T;
}

export async function apiFetch<T>(path: string, options: ClientOptions = {}): Promise<T> {
  const { body, query, headers, ...init } = options;
  const response = await fetch(buildUrl(path, query), {
    ...init,
    credentials: "same-origin",
    headers: {
      Accept: "application/json",
      ...(body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...csrfHeader(init.method),
      ...(headers as Record<string, string> | undefined),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });

  if (response.status === 401 && typeof window !== "undefined") {
    // Full navigation on purpose: it drops all client state belonging to the expired session.
    const login = new URL("/login", window.location.origin);
    login.searchParams.set("reason", "expired");
    login.searchParams.set("next", window.location.pathname + window.location.search);
    window.location.assign(login.toString());
  }

  if (!response.ok) {
    const error = new ApiError(response.status, await problemFromResponse(response));
    const page = restrictedPage(error);
    // The account was limited while this page was open: go where it can be sorted out.
    if (page && typeof window !== "undefined" && window.location.pathname !== page) window.location.assign(page);
    throw error;
  }

  if (response.status === 204 || response.status === 202) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export const api = {
  get: <T>(path: string, query?: Query) => apiFetch<T>(path, { method: "GET", query }),
  post: <T>(path: string, body?: unknown) => apiFetch<T>(path, { method: "POST", body }),
  put: <T>(path: string, body?: unknown) => apiFetch<T>(path, { method: "PUT", body }),
  patch: <T>(path: string, body?: unknown) => apiFetch<T>(path, { method: "PATCH", body }),
  delete: <T = void>(path: string) => apiFetch<T>(path, { method: "DELETE" }),
};

/** File name from a Content-Disposition header (RFC 6266 `filename*` or `filename`). */
export function filenameFromContentDisposition(header: string | null, fallback: string): string {
  if (!header) return fallback;
  const encoded = /filename\*=(?:UTF-8'')?([^;]+)/i.exec(header)?.[1];
  const plain = /filename="?([^";]+)"?/i.exec(header)?.[1];
  const raw = encoded ?? plain;
  if (!raw) return fallback;
  try {
    const name = decodeURIComponent(raw.trim().replace(/^"|"$/g, ""));
    // Never trust path separators from a header.
    return name.replace(/[\\/]/g, "_") || fallback;
  } catch {
    return fallback;
  }
}

/** POSTs through the BFF and saves the binary response as a file (e.g. the agent package). */
export async function downloadFile(path: string, body: unknown, fallbackName: string): Promise<string> {
  const response = await fetch(buildUrl(path), {
    method: "POST",
    credentials: "same-origin",
    headers: { "Content-Type": "application/json", ...csrfHeader("POST") },
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    throw new ApiError(response.status, await problemFromResponse(response));
  }
  const name = filenameFromContentDisposition(response.headers.get("content-disposition"), fallbackName);
  const url = URL.createObjectURL(await response.blob());
  try {
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    document.body.appendChild(link);
    link.click();
    link.remove();
  } finally {
    URL.revokeObjectURL(url);
  }
  return name;
}
