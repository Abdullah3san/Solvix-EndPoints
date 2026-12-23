import { redirect } from "next/navigation";

/** /helpdesk has no page of its own (breadcrumb target): go to the ticket queue. */
export default function HelpdeskIndex() {
  redirect("/helpdesk/tickets");
}
