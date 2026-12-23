import "server-only";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import { serverConfig } from "@/lib/config";
import { apiUrl } from "@/lib/api/server";
import { ApiError, problemFromResponse } from "@/lib/api/errors";
import { isPlatformSessionValid, platformCookieName } from "./session";

/** Reads from the owner API with the owner's token. A session the API no longer accepts goes back to the sign-in page. */
export async function platformApi<T>(path: string): Promise<T> {
  const token = (await cookies()).get(platformCookieName(serverConfig.cookieSecure))?.value;
  if (!isPlatformSessionValid(token)) redirect("/platform/login?reason=expired");

  const response = await fetch(apiUrl(`platform/${path}`), {
    cache: "no-store",
    headers: { Accept: "application/json", Authorization: `Bearer ${token}` },
  });
  if (response.status === 401 || response.status === 403) redirect("/platform/login?reason=expired");
  if (!response.ok) throw new ApiError(response.status, await problemFromResponse(response));
  return (await response.json()) as T;
}
