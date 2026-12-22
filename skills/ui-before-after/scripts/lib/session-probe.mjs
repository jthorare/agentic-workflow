/**
 * Asks the build's auth API for the session before any browser opens, so a stack that is down or
 * whose auth service errors fails in seconds instead of after the 60 s sign-in wait.
 * Returns `{ ok: true }` or `{ ok: false, reason }`. A 200 or 401 both mean the API answered: the
 * local stack signs in on /login, so "no session yet" is normal here.
 */
export const probeSession = async (base, { fetchImpl = fetch, timeoutMs = 10_000 } = {}) => {
  if (process.env.UI_BEFORE_AFTER_SESSION_PROBE === "none") return { ok: true };
  const url = new URL("/api/auth/get-session", base).toString();
  try {
    const response = await fetchImpl(url, { signal: AbortSignal.timeout(timeoutMs) });
    if (response.status >= 500) return { ok: false, reason: `${url} answered ${response.status}` };
    return { ok: true };
  } catch (cause) {
    return { ok: false, reason: `${url} is not reachable (${cause?.message ?? cause})` };
  }
};
