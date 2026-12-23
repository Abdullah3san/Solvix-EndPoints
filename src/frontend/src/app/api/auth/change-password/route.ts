import { NextRequest, NextResponse } from "next/server";
import { cookies } from "next/headers";
import { SESSION_COOKIE, isSessionValid } from "@/lib/auth/session";
import type { AuthResponse } from "@/lib/api/types";
import { passThroughError, respondWithSession, upstreamUrl } from "../_shared";

/** Forwards the password change with the session token and swaps the cookie for the fresh token the API returns. */
export async function POST(request: NextRequest) {
  const token = (await cookies()).get(SESSION_COOKIE)?.value;
  if (!isSessionValid(token)) {
    return NextResponse.json({ title: "Unauthorized", status: 401, code: "unauthorized", detail: "Your session has expired." }, { status: 401 });
  }
  const upstream = await fetch(upstreamUrl("auth/change-password"), {
    method: "POST",
    headers: { "content-type": "application/json", accept: "application/json", authorization: `Bearer ${token}` },
    body: JSON.stringify(await request.json()),
    cache: "no-store",
  });
  if (!upstream.ok) return passThroughError(upstream);
  return respondWithSession((await upstream.json()) as AuthResponse);
}
