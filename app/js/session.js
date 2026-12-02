// What this visitor gets, from the host's /api/status and /api/me (both null when not served by the host).

/**
 * @returns {{ serverState: boolean, canRefresh: boolean, auth: 'none'|'signin'|'signedin', name: string|null }}
 *   serverState: keep lists on the host (owner only); otherwise in this browser.
 *   auth: which header link to show.
 */
export function sessionView(status, me) {
  if (!status || !me) return { serverState: false, canRefresh: false, auth: 'none', name: null };
  return {
    serverState: me.isOwner === true,
    canRefresh: me.isOwner === true && status.configured === true,
    auth: !me.signInAvailable ? 'none' : me.signedIn ? 'signedin' : 'signin',
    name: me.signedIn ? me.name ?? null : null,
  };
}

export const signInUrl = () => `/.auth/login/github?post_login_redirect_uri=${encodeURIComponent('/')}`;
export const signOutUrl = () => `/.auth/logout?post_logout_redirect_uri=${encodeURIComponent('/')}`;
