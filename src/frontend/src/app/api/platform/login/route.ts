import { NextRequest, NextResponse } from "next/server";
import { passThrough, postUpstream, rejectCsrf } from "@/lib/auth/bff";
import { platformSessionResponse } from "@/lib/platform/bff";
import type { PlatformLoginResponse } from "@/lib/platform/types";

/** Signs the platform owner in. When the account has a second factor the form sends everything again with the code. */
export async function POST(request: NextRequest) {
  const rejected = rejectCsrf(request);
  if (rejected) return rejected;

  const upstream = await postUpstream(request, "platform/auth/login", await request.json());
  if (!upstream.ok) return passThrough(upstream);

  const login = (await upstream.json()) as PlatformLoginResponse;
  if (login.mfaRequired || !login.session) {
    return NextResponse.json({ mfaRequired: true }, { headers: { "cache-control": "no-store" } });
  }
  return platformSessionResponse(login.session);
}
