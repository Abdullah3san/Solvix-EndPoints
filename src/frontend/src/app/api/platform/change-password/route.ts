import { NextRequest, NextResponse } from "next/server";
import { cookies } from "next/headers";
import { serverConfig } from "@/lib/config";
import { PLATFORM_COOKIE, isPlatformSessionValid, platformCookieOptions } from "@/lib/platform/session";
import { passThroughError, upstreamUrl } from "../../auth/_shared";

/** Changes the owner's own password and swaps the cookie for the fresh token the API issues. */
export async function POST(request: NextRequest) {
  const token = (await cookies()).get(PLATFORM_COOKIE)?.value;
  if (!isPlatformSessionValid(token)) {
    return NextResponse.json({ title: "Unauthorized", status: 401, code: "unauthorized", detail: "Your session has expired." }, { status: 401 });
  }
  const upstream = await fetch(upstreamUrl("platform/auth/change-password"), {
    method: "POST",
    headers: { "content-type": "application/json", accept: "application/json", authorization: `Bearer ${token}` },
    body: JSON.stringify(await request.json()),
    cache: "no-store",
  });
  if (!upstream.ok) return passThroughError(upstream);

  const { accessToken, ...session } = (await upstream.json()) as { accessToken: string; expiresAtUtc: string };
  const response = NextResponse.json(session);
  response.cookies.set(PLATFORM_COOKIE, accessToken, platformCookieOptions(session.expiresAtUtc, serverConfig.cookieSecure));
  return response;
}
