import { decodeJwtPayload } from "@/lib/auth/session";

/**
 * Session of the platform owner (who runs this installation). It lives in its own
 * cookie: a company token has no `padm` claim and an owner token names no company,
 * so neither opens the other's area. The API enforces the same split.
 */
const BASE_NAME = "solvix_platform";

export function platformCookieName(secure: boolean): string {
  return (secure ? "__Host-" : "") + BASE_NAME;
}

export interface PlatformClaims {
  sub: string;
  email?: string;
  name?: string;
  /** Identifies the credentials the token was issued for; only the API can tell whether they are current. */
  padm: string;
  exp: number;
}

/** Reads the claims WITHOUT verifying the signature. For page routing only: the API verifies every request. */
export function parsePlatformClaims(token: string | undefined | null): PlatformClaims | null {
  const payload = decodeJwtPayload<PlatformClaims>(token);
  if (!payload || typeof payload.sub !== "string" || typeof payload.padm !== "string" || !payload.padm || typeof payload.exp !== "number") return null;
  return payload as PlatformClaims;
}

export function isPlatformSessionValid(token: string | undefined | null, now: number = Date.now()): boolean {
  const claims = parsePlatformClaims(token);
  return claims !== null && claims.exp * 1000 > now + 30_000;
}

/** Strict, unlike the company session: nothing outside this site ever needs to link into the owner console. */
export function platformCookieOptions(expiresAtUtc: string, secure: boolean) {
  return { httpOnly: true, sameSite: "strict" as const, secure, path: "/", expires: new Date(expiresAtUtc) };
}

export function expiredPlatformCookieOptions(secure: boolean) {
  return { httpOnly: true, sameSite: "strict" as const, secure, path: "/", maxAge: 0 };
}
