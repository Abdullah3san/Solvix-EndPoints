"use client";

import { ApiError, problemFromResponse } from "@/lib/api/errors";

/** Browser calls to the platform API go through the BFF, which holds the owner's httpOnly cookie. */
const PREFIX = "/api/platform/proxy/v1/platform";

type Query = Record<string, string | number | boolean | null | undefined>;

async function call<T>(method: string, path: string, body?: unknown, query?: Query): Promise<T> {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value === undefined || value === null || value === "") continue;
    params.set(key, String(value));
  }
  const qs = params.toString();
  const response = await fetch(`${PREFIX}/${path.replace(/^\/+/, "")}${qs ? `?${qs}` : ""}`, {
    method,
    credentials: "same-origin",
    headers: { Accept: "application/json", ...(body !== undefined ? { "Content-Type": "application/json" } : {}) },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });

  if (response.status === 401 && typeof window !== "undefined") {
    // Full navigation on purpose: it drops all client state (including any temporary password on screen).
    window.location.assign(new URL("/platform/login?reason=expired", window.location.origin).toString());
  }
  if (!response.ok) throw new ApiError(response.status, await problemFromResponse(response));
  return (await response.json()) as T;
}

export const platform = {
  get: <T>(path: string, query?: Query) => call<T>("GET", path, undefined, query),
  post: <T>(path: string, body?: unknown) => call<T>("POST", path, body),
  put: <T>(path: string, body?: unknown) => call<T>("PUT", path, body),
};
