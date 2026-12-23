import { redirect } from "next/navigation";

/** /account has no page of its own (breadcrumb target): go to the account security settings. */
export default function AccountIndex() {
  redirect("/account/security");
}
