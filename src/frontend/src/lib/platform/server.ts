import "server-only";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import { serverConfig } from "@/lib/config";
import { ApiError, problemFromResponse } from "@/lib/api/errors";
import { PLATFORM_COOKIE, isPlatformSessionValid } from "./session";

export async function getPlatformToken(): Promise<string | null> {
  const token = (await cookies()).get(PLATFORM_COOKIE)?.value;
  return isPlatformSessionValid(token) ? token! : null;
}

/** Server-side call to the platform API with the owner's token. A refused session sends the owner back to sign in. */
export async function platformApi<T>(path: string): Promise<T> {
  const token = await getPlatformToken();
  if (!token) redirect("/platform/login?reason=expired");

  const response = await fetch(`${serverConfig.apiBaseUrl}/api/${serverConfig.apiVersion}/platform/${path.replace(/^\/+/, "")}`, {
    cache: "no-store",
    headers: { Accept: "application/json", Authorization: `Bearer ${token}` },
  });
  if (response.status === 401 || response.status === 403) redirect("/platform/login?reason=expired");
  if (!response.ok) throw new ApiError(response.status, await problemFromResponse(response));
  return (await response.json()) as T;
}
