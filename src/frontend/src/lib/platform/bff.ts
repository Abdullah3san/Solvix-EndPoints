import "server-only";
import { NextResponse, type NextRequest } from "next/server";
import { serverConfig } from "@/lib/config";
import { problem } from "@/lib/auth/bff";
import { expiredPlatformCookieOptions, isPlatformSessionValid, platformCookieName, platformCookieOptions } from "./session";
import type { PlatformSessionDto } from "./types";

export const platformCookie = platformCookieName(serverConfig.cookieSecure);

/** The owner's token from the cookie, or null when there is none or it has run out. */
export function platformToken(request: NextRequest): string | null {
  const token = request.cookies.get(platformCookie)?.value;
  return isPlatformSessionValid(token) ? token! : null;
}

export function sessionExpired(): NextResponse {
  return problem(401, "session_expired", "Unauthorized", "Your session has expired. Sign in again.");
}

/** Stores the token in the httpOnly cookie and tells the browser only who signed in. */
export function platformSessionResponse(session: PlatformSessionDto): NextResponse {
  const response = NextResponse.json({ mfaRequired: false, user: session.user }, { headers: { "cache-control": "no-store" } });
  response.cookies.set(platformCookie, session.accessToken, platformCookieOptions(session.expiresAtUtc, serverConfig.cookieSecure));
  return response;
}

export function clearPlatformCookie(response: NextResponse) {
  response.cookies.set(platformCookie, "", expiredPlatformCookieOptions(serverConfig.cookieSecure));
}
