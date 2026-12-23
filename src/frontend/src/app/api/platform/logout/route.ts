import { NextRequest, NextResponse } from "next/server";
import { rejectCsrf } from "@/lib/auth/bff";
import { clearPlatformCookie } from "@/lib/platform/bff";

export async function POST(request: NextRequest) {
  const rejected = rejectCsrf(request);
  if (rejected) return rejected;

  const response = NextResponse.json({ ok: true }, { headers: { "cache-control": "no-store" } });
  clearPlatformCookie(response);
  return response;
}
