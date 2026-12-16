import { NextResponse, type NextRequest } from "next/server";
import { SESSION_COOKIE, isSessionValid } from "@/lib/auth/session";
import { PLATFORM_COOKIE, isPlatformSessionValid } from "@/lib/platform/session";

// Sign-up is invite-only: companies are created by the platform owner, so there is no /register.
const PUBLIC_PATHS = new Set(["/login"]);
const PLATFORM_LOGIN = "/platform/login";

/** The owner console has its own cookie and login; a company session never opens it and vice versa. */
function platformGate(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  const authenticated = isPlatformSessionValid(request.cookies.get(PLATFORM_COOKIE)?.value);
  if (pathname === PLATFORM_LOGIN) {
    return authenticated ? NextResponse.redirect(new URL("/platform", request.url)) : NextResponse.next();
  }
  if (!authenticated) {
    const login = new URL(PLATFORM_LOGIN, request.url);
    if (pathname !== "/platform") login.searchParams.set("next", pathname + search);
    if (request.cookies.has(PLATFORM_COOKIE)) login.searchParams.set("reason", "expired");
    return NextResponse.redirect(login);
  }
  return NextResponse.next();
}

/**
 * Route gate: unauthenticated users are sent to /login, authenticated users
 * are kept out of the auth pages. API routes handle their own auth.
 */
export function proxy(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  if (pathname === "/platform" || pathname.startsWith("/platform/")) {
    return platformGate(request);
  }

  const authenticated = isSessionValid(request.cookies.get(SESSION_COOKIE)?.value);

  if (PUBLIC_PATHS.has(pathname)) {
    // A redirect with a reason (expired, suspended, subscription ended) means the API refused a session
    // the cookie still claims is valid: show the sign-in page instead of bouncing back into the app.
    if (authenticated && !request.nextUrl.searchParams.has("reason")) {
      return NextResponse.redirect(new URL("/dashboard", request.url));
    }
    return NextResponse.next();
  }

  if (!authenticated) {
    const login = new URL("/login", request.url);
    if (pathname !== "/") {
      login.searchParams.set("next", pathname + search);
    }
    if (request.cookies.has(SESSION_COOKIE)) {
      login.searchParams.set("reason", "expired");
    }
    return NextResponse.redirect(login);
  }

  if (pathname === "/") {
    return NextResponse.redirect(new URL("/dashboard", request.url));
  }

  return NextResponse.next();
}

export const config = {
  // Everything except Next internals, static assets and the API routes.
  matcher: ["/((?!api|_next/static|_next/image|favicon.ico|icon.svg|robots.txt).*)"],
};
