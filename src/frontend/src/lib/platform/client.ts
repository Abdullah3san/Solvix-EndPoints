"use client";

import { csrfHeader, withQuery, type Query } from "@/lib/api/client";
import { ApiError, problemFromResponse } from "@/lib/api/errors";

/** Browser calls to the owner API. They go through the BFF, which holds the owner's httpOnly cookie. */
const PREFIX = "/api/platform/proxy";

async function call<T>(method: string, path: string, body?: unknown, query?: Query): Promise<T> {
  const response = await fetch(withQuery(`${PREFIX}/${path}`, query), {
    method,
    credentials: "same-origin",
    headers: { Accept: "application/json", ...(body !== undefined ? { "Content-Type": "application/json" } : {}), ...csrfHeader(method) },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  if (response.status === 401) {
    // Full navigation on purpose: it drops all client state of the expired session.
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
