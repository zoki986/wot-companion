import { test } from 'node:test';
import assert from 'node:assert/strict';
import { sessionView, signInUrl } from '../js/session.js';

const status = { configured: true };

test('not served by the host (static copy or artifact): no server features', () => {
  assert.deepEqual(sessionView(null, null), { serverState: false, canRefresh: false, auth: 'none', name: null });
});

test('local host without an allowlist: you are the owner, no sign-in link', () => {
  assert.deepEqual(sessionView(status, { signedIn: false, name: null, isOwner: true, signInAvailable: false }),
    { serverState: true, canRefresh: true, auth: 'none', name: null });
});

test('public visitor: browser-only lists and a sign-in link', () => {
  assert.deepEqual(sessionView(status, { signedIn: false, name: null, isOwner: false, signInAvailable: true }),
    { serverState: false, canRefresh: false, auth: 'signin', name: null });
});

test('owner signed in: server lists and the update button', () => {
  assert.deepEqual(sessionView(status, { signedIn: true, name: 'allowed-user', isOwner: true, signInAvailable: true }),
    { serverState: true, canRefresh: true, auth: 'signedin', name: 'allowed-user' });
});

test('another signed-in account is a visitor with a sign-out link', () => {
  assert.deepEqual(sessionView(status, { signedIn: true, name: 'someone', isOwner: false, signInAvailable: true }),
    { serverState: false, canRefresh: false, auth: 'signedin', name: 'someone' });
});

test('owner without an app id configured gets no update button', () => {
  assert.equal(sessionView({ configured: false }, { signedIn: true, name: 'a', isOwner: true, signInAvailable: true }).canRefresh, false);
});

test('sign-in URL goes to GitHub through App Service and returns to the page', () => {
  assert.equal(signInUrl(), '/.auth/login/github?post_login_redirect_uri=%2F');
});
