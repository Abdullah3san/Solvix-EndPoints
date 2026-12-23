import type { NextRequest } from "next/server";
import { clientHeaders, hasDotSegment, passThrough, problem, rejectCsrf, upstreamUrl } from "@/lib/auth/bff";
import { platformToken, sessionExpired } from "@/lib/platform/bff";

/**
 * Backend-for-frontend of the owner console: /api/platform/proxy/... -> {API}/api/v1/platform/...
 *
 * Attaches the owner's token from its httpOnly cookie. Only the owner API is
 * reachable (the path is always placed below it) and the company session cookie
 * is never read here. The sign-in endpoints return tokens, so only their own
 * routes call them.
 */
async function forward(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
  const { path } = await context.params;
  if (!path?.length || path[0].toLowerCase() === "auth" || hasDotSegment(path)) {
    return problem(404, "not_found", "Not found");
  }

  const rejected = rejectCsrf(request);
  if (rejected) return rejected;

  const token = platformToken(request);
  if (!token) return sessionExpired();

  const hasBody = request.method !== "GET" && request.method !== "HEAD";
  const upstream = await fetch(`${upstreamUrl(`platform/${path.map(encodeURIComponent).join("/")}`)}${request.nextUrl.search}`, {
    method: request.method,
    headers: {
      ...clientHeaders(request),
      accept: "application/json",
      ...(hasBody ? { "content-type": "application/json" } : {}),
      authorization: `Bearer ${token}`,
    },
    body: hasBody ? await request.text() : undefined,
    cache: "no-store",
    redirect: "manual",
  });
  // Never cached: some of these responses carry a one-time password.
  return passThrough(upstream);
}

export const GET = forward;
export const POST = forward;
export const PUT = forward;
