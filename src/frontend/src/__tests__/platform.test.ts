import { describe, expect, it } from "vitest";
import { NextRequest } from "next/server";
import { proxy } from "@/proxy";
import { SESSION_COOKIE, isSessionValid } from "@/lib/auth/session";
import { PLATFORM_COOKIE, isPlatformSessionValid, parsePlatformClaims } from "@/lib/platform/session";
import { addDays, fromDateInput, limitText, remaining, toDateInput } from "@/lib/platform/format";

function makeToken(payload: Record<string, unknown>): string {
  const encode = (obj: unknown) => Buffer.from(JSON.stringify(obj)).toString("base64url");
  return `${encode({ alg: "HS256", typ: "JWT" })}.${encode(payload)}.signature`;
}

const future = Math.floor(Date.now() / 1000) + 3600;
const platformToken = makeToken({ sub: "owner", email: "o@x.test", padm: "true", exp: future });
const tenantToken = makeToken({ sub: "u1", tid: "t1", tslug: "acme", role: "Owner", exp: future });

function request(path: string, cookies: Record<string, string> = {}) {
  const header = Object.entries(cookies).map(([k, v]) => `${k}=${v}`).join("; ");
  return new NextRequest(`http://localhost:3000${path}`, { headers: header ? { cookie: header } : {} });
}

describe("platform session", () => {
  it("only accepts tokens carrying the platform claim and no tenant is needed", () => {
    expect(parsePlatformClaims(platformToken)).toMatchObject({ sub: "owner", padm: "true" });
    expect(parsePlatformClaims(tenantToken)).toBeNull();
    expect(parsePlatformClaims(makeToken({ sub: "owner", padm: "false", exp: future }))).toBeNull();
    expect(parsePlatformClaims("garbage")).toBeNull();
    expect(parsePlatformClaims(undefined)).toBeNull();
  });

  it("is a separate identity from a company session in both directions", () => {
    expect(isPlatformSessionValid(platformToken)).toBe(true);
    expect(isPlatformSessionValid(tenantToken)).toBe(false);
    // A platform token has no tenant, so it can never open the company app.
    expect(isSessionValid(platformToken)).toBe(false);
    expect(isSessionValid(tenantToken)).toBe(true);
  });

  it("treats tokens expiring within 30 seconds as invalid", () => {
    const now = 1_700_000_000_000;
    expect(isPlatformSessionValid(makeToken({ sub: "o", padm: "true", exp: now / 1000 + 60 }), now)).toBe(true);
    expect(isPlatformSessionValid(makeToken({ sub: "o", padm: "true", exp: now / 1000 + 10 }), now)).toBe(false);
  });
});

describe("route gates", () => {
  it("sends anonymous visitors of the owner console to its own sign-in", () => {
    const response = proxy(request("/platform/companies/abc"));
    expect(response.status).toBe(307);
    const location = new URL(response.headers.get("location")!);
    expect(location.pathname).toBe("/platform/login");
    expect(location.searchParams.get("next")).toBe("/platform/companies/abc");
  });

  it("does not let a company session into the owner console", () => {
    const response = proxy(request("/platform", { [SESSION_COOKIE]: tenantToken }));
    expect(new URL(response.headers.get("location")!).pathname).toBe("/platform/login");
  });

  it("lets the owner in and keeps them out of the sign-in page", () => {
    expect(proxy(request("/platform", { [PLATFORM_COOKIE]: platformToken })).headers.get("location")).toBeNull();
    const login = proxy(request("/platform/login", { [PLATFORM_COOKIE]: platformToken }));
    expect(new URL(login.headers.get("location")!).pathname).toBe("/platform");
  });

  it("does not let the owner cookie open the company app", () => {
    const response = proxy(request("/dashboard", { [PLATFORM_COOKIE]: platformToken }));
    expect(new URL(response.headers.get("location")!).pathname).toBe("/login");
  });

  it("has no public registration page any more: it requires a session like any other route", () => {
    const response = proxy(request("/register"));
    expect(new URL(response.headers.get("location")!).pathname).toBe("/login");
  });

  it("shows the sign-in page with the reason even when the cookie still looks valid", () => {
    // Otherwise a suspended company would loop between /dashboard and /login.
    const response = proxy(request("/login?reason=subscription", { [SESSION_COOKIE]: tenantToken }));
    expect(response.headers.get("location")).toBeNull();
    const plain = proxy(request("/login", { [SESSION_COOKIE]: tenantToken }));
    expect(new URL(plain.headers.get("location")!).pathname).toBe("/dashboard");
  });
});

describe("subscription formatting", () => {
  it("describes the time left", () => {
    expect(remaining(null)).toBe("No expiry");
    expect(remaining(12)).toBe("12 days left");
    expect(remaining(1)).toBe("1 day left");
    expect(remaining(0)).toBe("0 days left");
    expect(remaining(-3)).toBe("Expired 3 days ago");
  });

  it("describes limits", () => {
    expect(limitText(null)).toBe("Unlimited");
    expect(limitText(25)).toBe("25");
  });

  it("round-trips dates and expires at the end of the chosen day", () => {
    expect(fromDateInput("")).toBeNull();
    expect(fromDateInput("2027-03-31")).toBe("2027-03-31T23:59:59.000Z");
    expect(toDateInput("2027-03-31T23:59:59.000Z")).toBe("2027-03-31");
    expect(toDateInput(null)).toBe("");
    expect(addDays(new Date("2027-01-30T10:00:00Z"), 5)).toBe("2027-02-04");
  });
});
