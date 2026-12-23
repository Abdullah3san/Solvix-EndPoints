import Link from "next/link";
import { buttonClasses } from "@/components/ui/button";

export default function CompanyNotFound() {
  return (
    <div className="space-y-4 py-16 text-center">
      <h1 className="text-2xl font-semibold">Not found</h1>
      <p className="text-sm text-muted-foreground">There is no such company.</p>
      <Link href="/platform" className={buttonClasses({ variant: "outline" })}>
        All companies
      </Link>
    </div>
  );
}
