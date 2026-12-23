import type { NextRequest } from "next/server";
import { passThrough, postUpstream, rejectCsrf } from "@/lib/auth/bff";
import { platformSessionResponse, platformToken, sessionExpired } from "@/lib/platform/bff";
import type { PlatformSessionDto } from "@/lib/platform/types";

/** Changes the owner's password. That ends every token issued before, so the cookie is replaced with the new one. */
export async function POST(request: NextRequest) {
  const rejected = rejectCsrf(request);
  if (rejected) return rejected;

  const token = platformToken(request);
  if (!token) return sessionExpired();

  const upstream = await postUpstream(request, "platform/auth/change-password", await request.json(), token);
  if (!upstream.ok) return passThrough(upstream);
  return platformSessionResponse((await upstream.json()) as PlatformSessionDto);
}
