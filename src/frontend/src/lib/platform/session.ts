/**
 * Session of the platform owner (the operator of this installation). Deliberately a different cookie from the
 * company session: a company token has no `padm` claim and a platform token has no tenant, so neither can open
 * the other's area, and the API enforces the same split.
 */
export const PLATFORM_COOKIE = "solvix_platform";

export interface PlatformClaims {
  sub: string;
  email?: string;
  name?: string;
  padm: string;
  exp: number;
}

function base64UrlDecode(input: string): string {
  const normalized = input.replace(/-/g, "+").replace(/_/g, "/");
  const padded = normalized + "=".repeat((4 - (normalized.length % 4)) % 4);
  if (typeof atob === "function") {
    const binary = atob(padded);
    return new TextDecoder().decode(Uint8Array.from(binary, (c) => c.charCodeAt(0)));
  }
  return Buffer.from(padded, "base64").toString("utf8");
}

/** Reads claims WITHOUT verifying the signature: UX routing only, the API verifies every request. */
export function parsePlatformClaims(token: string | undefined | null): PlatformClaims | null {
  if (!token) return null;
  const parts = token.split(".");
  if (parts.length !== 3) return null;
  try {
    const payload = JSON.parse(base64UrlDecode(parts[1])) as Partial<PlatformClaims>;
    if (typeof payload.sub !== "string" || payload.padm !== "true" || typeof payload.exp !== "number") return null;
    return payload as PlatformClaims;
  } catch {
    return null;
  }
}

export function isPlatformSessionValid(token: string | undefined | null, now: number = Date.now()): boolean {
  const claims = parsePlatformClaims(token);
  return claims !== null && claims.exp * 1000 > now + 30_000;
}

export function platformCookieOptions(expiresAtUtc: string, secure: boolean) {
  return { httpOnly: true, sameSite: "strict" as const, secure, path: "/", expires: new Date(expiresAtUtc) };
}
