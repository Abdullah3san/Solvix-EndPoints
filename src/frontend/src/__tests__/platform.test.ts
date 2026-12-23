import { NextRequest } from "next/server";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { PlanDto, SubscriptionDto } from "@/lib/api/types";
import { isSessionValid } from "@/lib/auth/session";
import { addDays, draftFromSubscription, hasEnded, lastSegment, parseMoney, remaining, termsFromDraft, timeLeft, type TermsDraft } from "@/lib/platform/format";
import { isPlatformSessionValid, parsePlatformClaims, platformCookieName, platformCookieOptions } from "@/lib/platform/session";
import { proxy } from "@/proxy";
import { GET as companyGet, POST as companyPost } from "@/app/api/proxy/[...path]/route";
import { GET as platformGet, POST as platformPost } from "@/app/api/platform/proxy/[...path]/route";
import { POST as platformLogin } from "@/app/api/platform/login/route";

function makeToken(payload: Record<string, unknown>): string {
  const encode = (obj: unknown) => Buffer.from(JSON.stringify(obj)).toString("base64url");
  return `${encode({ alg: "HS256", typ: "JWT" })}.${encode(payload)}.signature`;
}

const exp = Math.floor(Date.now() / 1000) + 3600;
const ownerToken = makeToken({ sub: "owner", email: "o@x.test", padm: "1700000000000.0", exp });
const companyToken = makeToken({ sub: "u1", tid: "t1", tslug: "acme", sid: "s1", exp });
const csrf = "c".repeat(64);

function request(path: string, cookies: Record<string, string> = {}, init: { method?: string; headers?: Record<string, string>; body?: string } = {}) {
  const cookie = Object.entries(cookies).map(([k, v]) => `${k}=${v}`).join("; ");
  return new NextRequest(`http://localhost:3000${path}`, { ...init, headers: { ...init.headers, ...(cookie ? { cookie } : {}) } });
}

const location = (response: Response) => {
  const value = response.headers.get("location");
  return value ? new URL(value) : null;
};

afterEach(() => vi.unstubAllGlobals());

describe("owner session", () => {
  it("is recognised by its credential stamp and never mixed up with a company session", () => {
    expect(parsePlatformClaims(ownerToken)).toMatchObject({ sub: "owner", padm: "1700000000000.0" });
    expect(isPlatformSessionValid(ownerToken)).toBe(true);
    expect(isPlatformSessionValid(companyToken)).toBe(false);
    expect(isSessionValid(ownerToken)).toBe(false);
    for (const bad of [undefined, null, "", "garbage", "a.b.c", makeToken({ sub: "o", padm: "", exp }), makeToken({ sub: "o", padm: true, exp })]) {
      expect(parsePlatformClaims(bad)).toBeNull();
    }
  });

  it("counts as over 30 seconds before the token does", () => {
    const now = 1_700_000_000_000;
    expect(isPlatformSessionValid(makeToken({ sub: "o", padm: "1.0", exp: now / 1000 + 60 }), now)).toBe(true);
    expect(isPlatformSessionValid(makeToken({ sub: "o", padm: "1.0", exp: now / 1000 + 10 }), now)).toBe(false);
  });

  it("lives in a strict, httpOnly cookie of its own", () => {
    expect(platformCookieName(true)).toBe("__Host-solvix_platform");
    expect(platformCookieOptions("2030-01-01T00:00:00Z", true)).toMatchObject({ httpOnly: true, sameSite: "strict", secure: true, path: "/" });
  });
});

describe("page gates", () => {
  it("send visitors of the console to its own sign-in page and remember where they wanted to go", async () => {
    const response = await proxy(request("/platform/companies/abc?x=1"));
    expect(location(response)?.pathname).toBe("/platform/login");
    expect(location(response)?.searchParams.get("next")).toBe("/platform/companies/abc?x=1");
    expect(response.cookies.get("solvix_csrf")?.value).toHaveLength(64);
  });

  it("do not accept a company session in the console, nor the owner in a company", async () => {
    expect(location(await proxy(request("/platform", { solvix_session: companyToken })))?.pathname).toBe("/platform/login");
    expect(location(await proxy(request("/dashboard", { solvix_platform: ownerToken })))?.pathname).toBe("/login");
  });

  it("let the owner in, and skip the sign-in page unless the API has just refused the session", async () => {
    const cookies = { solvix_platform: ownerToken };
    expect(location(await proxy(request("/platform", cookies)))).toBeNull();
    expect(location(await proxy(request("/platform/login", cookies)))?.pathname).toBe("/platform");
    // Otherwise a revoked owner would bounce between the two pages for ever.
    expect(location(await proxy(request("/platform/login?reason=expired", cookies)))).toBeNull();
  });

  it("no longer offer a public registration page", async () => {
    expect(location(await proxy(request("/register")))?.pathname).toBe("/login");
  });
});

describe("server routes", () => {
  const context = (...path: string[]) => ({ params: Promise.resolve({ path }) });

  function stubApi(status: number, body: unknown) {
    const api = vi.fn<typeof fetch>(async () => new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json" } }));
    vi.stubGlobal("fetch", api);
    return api;
  }

  it("keep the company proxy away from the console and from endpoints that return tokens", async () => {
    const api = stubApi(200, {});
    const cookies = { solvix_session: companyToken, solvix_csrf: csrf };
    for (const path of [["v1", "platform", "tenants"], ["v1", "Platform", "auth", "login"], ["v1", "auth", "login"], ["v1", "x", "..", "auth", "login"], ["v2", "devices"]]) {
      expect((await companyGet(request("/api/proxy", cookies), context(...path))).status).toBe(404);
      expect((await companyPost(request("/api/proxy", cookies, { method: "POST", headers: { "x-csrf-token": csrf } }), context(...path))).status).toBe(404);
    }
    expect(api).not.toHaveBeenCalled();
  });

  it("attach the owner's token and can only reach the owner API", async () => {
    const api = stubApi(200, { companies: 1 });
    const cookies = { solvix_platform: ownerToken, solvix_session: companyToken };
    const response = await platformGet(request("/api/platform/proxy/tenants?page=2", cookies), context("tenants"));
    expect(await response.json()).toEqual({ companies: 1 });
    expect(response.headers.get("cache-control")).toBe("no-store");
    const [url, init] = api.mock.calls[0];
    expect(String(url)).toMatch(/\/api\/v1\/platform\/tenants\?page=2$/);
    expect(new Headers(init?.headers).get("authorization")).toBe(`Bearer ${ownerToken}`);

    for (const path of [["auth", "login"], ["AUTH", "change-password"], ["..", "users"]]) {
      expect((await platformGet(request("/api/platform/proxy", cookies), context(...path))).status).toBe(404);
    }
    expect(api).toHaveBeenCalledTimes(1);
  });

  it("refuse the owner's calls without a session or without the CSRF token", async () => {
    const api = stubApi(200, {});
    expect((await platformGet(request("/api/platform/proxy/summary", { solvix_session: companyToken }), context("summary"))).status).toBe(401);
    const forged = await platformPost(request("/api/platform/proxy/tenants", { solvix_platform: ownerToken, solvix_csrf: csrf }, { method: "POST", body: "{}" }), context("tenants"));
    expect(forged.status).toBe(403);
    expect(api).not.toHaveBeenCalled();
  });

  it("sign the owner in without ever showing the token to the browser", async () => {
    const login = () =>
      platformLogin(request("/api/platform/login", { solvix_csrf: csrf }, { method: "POST", headers: { "x-csrf-token": csrf }, body: JSON.stringify({ email: "o@x.test", password: "p" }) }));

    stubApi(200, { mfaRequired: true, session: null });
    const challenge = await login();
    expect(await challenge.json()).toEqual({ mfaRequired: true });
    expect(challenge.cookies.get("solvix_platform")).toBeUndefined();

    stubApi(200, { mfaRequired: false, session: { accessToken: ownerToken, expiresAtUtc: "2030-01-01T00:00:00Z", user: { id: "owner", email: "o@x.test", displayName: "O" } } });
    const done = await login();
    expect(done.cookies.get("solvix_platform")).toMatchObject({ value: ownerToken, httpOnly: true, sameSite: "strict" });
    expect(await done.text()).not.toContain(ownerToken);
  });
});

describe("subscription terms", () => {
  const draft: TermsDraft = { planCode: "starter", kind: "paid", interval: "Monthly", deviceLimit: "", price: "", endsOn: "" };

  const starter = { code: "starter", deviceLimit: 25, monthlyPriceMinor: 4900, annualPriceMinor: 49000 } as PlanDto;
  const custom = { code: "enterprise", deviceLimit: null, monthlyPriceMinor: null, annualPriceMinor: null } as PlanDto;

  it("read amounts exactly", () => {
    expect(parseMoney("49")).toBe(4900);
    expect(parseMoney("1,250.5")).toBe(125050);
    expect(parseMoney("0.07")).toBe(7);
    // 1.005 * 100 and friends must never be rounded silently.
    for (const bad of ["", "abc", "-5", "1.005", "1e3", "$49"]) expect(parseMoney(bad)).toBeNull();
  });

  it("leave out what the plan decides and end on the last second of the chosen day", () => {
    expect(termsFromDraft(draft, starter)).toEqual({ errors: {}, terms: { planCode: "starter", isTrial: false, interval: "Monthly", deviceLimit: null, unitPriceMinor: null, periodEndUtc: null } });
    expect(termsFromDraft({ ...draft, deviceLimit: "40", price: "99.90", endsOn: "2027-03-31" }, starter).terms).toMatchObject({ deviceLimit: 40, unitPriceMinor: 9990, periodEndUtc: "2027-03-31T23:59:59Z" });
    // A price typed before switching to a trial is not sent.
    expect(termsFromDraft({ ...draft, kind: "trial", price: "99" }, starter)).toMatchObject({ errors: {}, terms: { isTrial: true, unitPriceMinor: null } });
  });

  it("report what cannot be sent", () => {
    expect(termsFromDraft({ ...draft, deviceLimit: "0", price: "free" }, starter).errors).toEqual({ deviceLimit: expect.any(String), unitPriceMinor: expect.any(String) });
    // A custom plan has no values of its own; a trial of it still needs a limit, but no price.
    expect(termsFromDraft({ ...draft, planCode: "enterprise" }, custom).errors).toEqual({ deviceLimit: expect.any(String), unitPriceMinor: expect.any(String) });
    expect(termsFromDraft({ ...draft, planCode: "enterprise", kind: "trial" }, custom).errors).toEqual({ deviceLimit: expect.any(String) });
    expect(termsFromDraft({ ...draft, planCode: "enterprise", deviceLimit: "500", price: "0" }, custom).errors).toEqual({});
  });

  it("start the form from what the company has now", () => {
    const now = new Date("2027-01-10T12:00:00Z");
    const current = {
      planCode: "business", planName: "Business", status: "Active", interval: "Annual", deviceLimit: 80, unitPriceMinor: 120005, currency: "USD",
      trialEndsAtUtc: null, currentPeriodStartUtc: "2026-06-01T00:00:00Z", currentPeriodEndUtc: "2027-06-01T00:00:00Z",
    } as SubscriptionDto;
    expect(draftFromSubscription(current, now)).toEqual({ planCode: "business", kind: "paid", interval: "Annual", deviceLimit: "80", price: "1200.05", endsOn: "2027-06-01" });
    const lapsed = { ...current, status: "Expired", unitPriceMinor: 0, trialEndsAtUtc: "2027-01-01T00:00:00Z", currentPeriodEndUtc: "2027-01-01T00:00:00Z" } as SubscriptionDto;
    // An end date in the past would only be refused, so the field starts empty.
    expect(draftFromSubscription(lapsed, now)).toMatchObject({ kind: "trial", price: "", endsOn: "" });
    expect(hasEnded(lapsed)).toBe(true);
    expect(hasEnded(current)).toBe(false);
    expect(hasEnded(null)).toBe(true);
    expect(timeLeft(current, now)).toBe("142 days left");
    expect(timeLeft({ ...current, status: "Cancelled" }, now)).toBe("ended early");
    expect(timeLeft(lapsed, now)).toBe("ended 9 days ago");
  });

  it("describe dates and field errors for people", () => {
    const now = new Date("2027-01-30T10:00:00Z");
    expect(remaining("2027-02-11T09:00:00Z", now)).toBe("12 days left");
    expect(remaining("2027-01-30T23:59:59Z", now)).toBe("1 day left");
    expect(remaining("2027-01-30T01:00:00Z", now)).toBe("ended today");
    expect(remaining("2027-01-27T10:00:00Z", now)).toBe("ended 3 days ago");
    expect(addDays(now, 5)).toBe("2027-02-04");
    expect(lastSegment({ "subscription.deviceLimit": "too low", companyName: "required" })).toEqual({ deviceLimit: "too low", companyName: "required" });
  });
});
