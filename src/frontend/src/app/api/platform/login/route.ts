import { NextRequest, NextResponse } from "next/server";
import { serverConfig } from "@/lib/config";
import { PLATFORM_COOKIE, platformCookieOptions } from "@/lib/platform/session";
import { passThroughError, upstreamUrl } from "../../auth/_shared";

/** Signs the platform owner in; the token is kept in an httpOnly, same-site=strict cookie and never returned to the browser. */
export async function POST(request: NextRequest) {
  const upstream = await fetch(upstreamUrl("platform/auth/login"), {
    method: "POST",
    headers: { "content-type": "application/json", accept: "application/json" },
    body: JSON.stringify({ ...(await request.json()), tenantSlug: null }),
    cache: "no-store",
  });
  if (!upstream.ok) return passThroughError(upstream);

  const { accessToken, ...session } = (await upstream.json()) as { accessToken: string; expiresAtUtc: string };
  const response = NextResponse.json(session);
  response.cookies.set(PLATFORM_COOKIE, accessToken, platformCookieOptions(session.expiresAtUtc, serverConfig.cookieSecure));
  return response;
}
