import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { serverApi } from "@/lib/api/server";
import type { CurrentUserDto, PasswordRulesDto } from "@/lib/api/types";
import { ReplacePasswordForm } from "@/components/features/auth-forms";

export const metadata: Metadata = { title: "Choose your own password" };
export const dynamic = "force-dynamic";

export default async function ChangePasswordPage() {
  const session = await serverApi<CurrentUserDto>("auth/me");
  // Everyone else changes their password on their account page.
  if (!session.passwordChangeRequired) redirect("/account/security");
  return <ReplacePasswordForm email={session.user.email} rules={await serverApi<PasswordRulesDto>("auth/me/password-rules")} />;
}
