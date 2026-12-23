import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { NewCompanyForm } from "@/components/features/platform/new-company-form";
import { PlatformLoginForm, safePlatformNext } from "@/components/features/platform/platform-login-form";
import { ReplacePasswordForm } from "@/components/features/auth-forms";
import { ToastProvider } from "@/components/providers/toast-provider";
import type { PasswordRulesDto, PlanDto } from "@/lib/api/types";

const router = { replace: vi.fn(), refresh: vi.fn(), push: vi.fn() };
vi.mock("next/navigation", () => ({ useRouter: () => router, useSearchParams: () => new URLSearchParams("next=/platform/audit"), usePathname: () => "/platform" }));

const plans = [
  { id: "1", code: "starter", name: "Starter", description: null, deviceLimit: 25, monthlyPriceMinor: 4900, annualPriceMinor: 49000, currency: "USD", isCustom: false },
  { id: "2", code: "enterprise", name: "Enterprise", description: null, deviceLimit: null, monthlyPriceMinor: null, annualPriceMinor: null, currency: "USD", isCustom: true },
] satisfies PlanDto[];

let calls: { url: string; body: Record<string, unknown> }[];

function answer(...responses: { status?: number; body: unknown }[]) {
  calls = [];
  vi.stubGlobal("fetch", async (url: string, init: RequestInit) => {
    calls.push({ url, body: JSON.parse(String(init.body)) });
    const next = responses.shift()!;
    return new Response(JSON.stringify(next.body), { status: next.status ?? 200, headers: { "content-type": "application/json" } });
  });
}

const type = (label: RegExp, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });

beforeEach(() => Object.values(router).forEach((f) => f.mockClear()));
afterEach(() => vi.unstubAllGlobals());

describe("owner sign-in", () => {
  it("only follows links inside the console", () => {
    expect(safePlatformNext("/platform/companies/1?x=1")).toBe("/platform/companies/1?x=1");
    for (const bad of [null, "/dashboard", "/platformer", "//evil.test", "https://evil.test", "/platform//evil.test"]) expect(safePlatformNext(bad)).toBe("/platform");
  });

  it("asks for the second factor only when the account has one, then sends everything together", async () => {
    answer({ body: { mfaRequired: true } }, { status: 401, body: { status: 401, code: "mfa_code_invalid", detail: "The code is not valid." } }, { body: { mfaRequired: false } });
    render(<PlatformLoginForm />);
    type(/e-mail/i, "owner@x.test");
    type(/password/i, "secret");
    fireEvent.click(screen.getByRole("button", { name: "Sign in" }));

    fireEvent.change(await screen.findByLabelText(/authentication code/i), { target: { value: "000000" } });
    fireEvent.click(screen.getByRole("button", { name: "Verify" }));
    expect(await screen.findByText("The code is not valid.")).toBeInTheDocument();
    expect(router.replace).not.toHaveBeenCalled();

    type(/authentication code/i, "123456");
    fireEvent.click(screen.getByRole("button", { name: "Verify" }));
    await waitFor(() => expect(router.replace).toHaveBeenCalledWith("/platform/audit"));
    expect(calls[2]).toEqual({ url: "/api/platform/login", body: { email: "owner@x.test", password: "secret", code: "123456", recoveryCode: null } });
  });
});

describe("new company", () => {
  const renderForm = () => render(<ToastProvider><NewCompanyForm plans={plans} /></ToastProvider>);

  it("creates it with the agreed terms and shows the temporary password once", async () => {
    answer({ status: 201, body: { company: { id: "c1", name: "Acme", slug: "acme" }, ownerEmail: "jane@acme.test", temporaryPassword: "Temp-Pass-1234" } });
    renderForm();
    type(/company name/i, " Acme ");
    type(/administrator's name/i, "Jane");
    type(/administrator's e-mail/i, "jane@acme.test");
    type(/type/i, "paid");
    type(/price per month/i, "59.50");
    fireEvent.click(screen.getByRole("button", { name: "Create company" }));

    expect(await screen.findByTestId("temporary-password")).toHaveTextContent("Temp-Pass-1234");
    expect(calls).toEqual([
      {
        url: "/api/platform/proxy/tenants",
        body: {
          companyName: "Acme",
          slug: null,
          ownerEmail: "jane@acme.test",
          ownerDisplayName: "Jane",
          subscription: { planCode: "starter", isTrial: false, interval: "Monthly", deviceLimit: null, unitPriceMinor: 5950, periodEndUtc: null },
        },
      },
    ]);
  });

  it("puts the API's errors next to their fields, also those of the subscription", async () => {
    answer({ status: 400, body: { status: 400, code: "validation_failed", title: "Validation failed", errors: { slug: ["Reserved."], "subscription.deviceLimit": ["Too many."] } } });
    renderForm();
    type(/company name/i, "Acme");
    type(/administrator's name/i, "Jane");
    type(/administrator's e-mail/i, "jane@acme.test");
    fireEvent.click(screen.getByRole("button", { name: "Create company" }));
    expect(await screen.findByText("Reserved.")).toBeInTheDocument();
    expect(screen.getByText("Too many.")).toBeInTheDocument();
  });

  it("does not carry the end of a trial over to a paid plan", () => {
    renderForm();
    type(/trial ends/i, "2030-01-15");
    expect(screen.getByLabelText(/trial ends/i)).toHaveValue("2030-01-15");
    type(/type/i, "paid");
    expect(screen.getByLabelText(/paid until/i)).toHaveValue("");
  });

  it("asks for a limit and a price when the plan has none", () => {
    renderForm();
    type(/type/i, "paid");
    type(/^plan/i, "enterprise");
    expect(within(screen.getByLabelText(/device limit/i).parentElement!).getByText(/no limit of its own/i)).toBeInTheDocument();
    expect(screen.getByText(/no price of its own/i)).toBeInTheDocument();
  });
});

describe("temporary password", () => {
  const rules = { minLength: 10, maxLength: 128, requireUppercase: true, requireLowercase: true, requireDigit: true, requireSymbol: false } as PasswordRulesDto;

  it("has to be replaced before anything else opens", async () => {
    answer({ body: {} });
    render(<ReplacePasswordForm email="jane@acme.test" rules={rules} />);
    type(/temporary password/i, "Temp-Pass-1234");
    type(/^new password/i, "My-0wn-password");
    type(/repeat new password/i, "different");
    fireEvent.click(screen.getByRole("button", { name: "Save and continue" }));
    expect(screen.getByText("The passwords do not match.")).toBeInTheDocument();
    expect(calls).toHaveLength(0);

    type(/repeat new password/i, "My-0wn-password");
    fireEvent.click(screen.getByRole("button", { name: "Save and continue" }));
    await waitFor(() => expect(router.replace).toHaveBeenCalledWith("/dashboard"));
    expect(calls[0].body).toEqual({ currentPassword: "Temp-Pass-1234", newPassword: "My-0wn-password" });
  });
});
