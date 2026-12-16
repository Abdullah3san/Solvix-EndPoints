import type { Metadata } from "next";
import { ChangePasswordForm } from "@/components/features/auth-forms";

export const metadata: Metadata = { title: "Choose a new password" };

export default function ChangePasswordPage() {
  return <ChangePasswordForm />;
}
