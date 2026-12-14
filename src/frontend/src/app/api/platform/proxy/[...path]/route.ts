import { NextRequest, NextResponse } from "next/server";
import { cookies } from "next/headers";
import { serverConfig } from "@/lib/config";
import { PLATFORM_COOKIE, isPlatformSessionValid } from "@/lib/platform/session";

/**
 * Backend-for-frontend for the owner console: /api/platform/proxy/v1/platform/... -> {API}/api/v1/platform/...
 * Attaches the owner's cookie as a bearer token. Only the platform API is reachable through it, so this route can
 * never be used to call tenant endpoints, and a company session cookie is never read here.
 */
const FORWARDED_REQUEST_HEADERS = ["content-type", "accept", "x-correlation-id"];
const FORWARDED_RESPONSE_HEADERS = ["content-type", "x-correlation-id"];

async function forward(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
  const { path } = await context.params;
  if (path.length < 2 || path[0] !== serverConfig.apiVersion || path[1] !== "platform") {
    return NextResponse.json({ title: "Not found", status: 404, code: "not_found" }, { status: 404 });
  }

  const token = (await cookies()).get(PLATFORM_COOKIE)?.value;
  if (!isPlatformSessionValid(token)) {
    return NextResponse.json(
      { title: "Unauthorized", status: 401, code: "unauthorized", detail: "Your session has expired." },
      { status: 401, headers: { "content-type": "application/problem+json" } },
    );
  }

  const upstream = new URL(`${serverConfig.apiBaseUrl}/api/${path.map(encodeURIComponent).join("/")}`);
  upstream.search = request.nextUrl.search;

  const headers = new Headers();
  for (const name of FORWARDED_REQUEST_HEADERS) {
    const value = request.headers.get(name);
    if (value) headers.set(name, value);
  }
  headers.set("authorization", `Bearer ${token}`);

  const hasBody = request.method !== "GET" && request.method !== "HEAD";
  const response = await fetch(upstream, {
    method: request.method,
    headers,
    body: hasBody ? await request.arrayBuffer() : undefined,
    cache: "no-store",
    redirect: "manual",
  });

  const responseHeaders = new Headers();
  for (const name of FORWARDED_RESPONSE_HEADERS) {
    const value = response.headers.get(name);
    if (value) responseHeaders.set(name, value);
  }
  // Responses can carry one-time temporary passwords: never cache them anywhere.
  responseHeaders.set("cache-control", "no-store");
  return new NextResponse(response.status === 204 ? null : response.body, { status: response.status, headers: responseHeaders });
}

export const GET = forward;
export const POST = forward;
export const PUT = forward;
