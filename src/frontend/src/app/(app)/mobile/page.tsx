import { redirect } from "next/navigation";

/** /mobile has no page of its own (breadcrumb target): go to the mobile device list. */
export default function MobileIndex() {
  redirect("/mobile/devices");
}
