import { readFile, readdir } from 'node:fs/promises';
import process from 'node:process';

const origin = process.env.DOCRESA_SMOKE_ORIGIN || 'https://127.0.0.1';
const host = process.env.DOCRESA_PUBLIC_HOST;
const messageDirectory = process.env.DOCRESA_SMTP_MESSAGE_DIRECTORY;
if (!host || !messageDirectory) throw new Error('Smoke-test host and SMTP message directory must be set.');

const cookies = new Map();
let csrfToken = '';

async function request(path, { method = 'GET', body } = {}) {
  const headers = new Headers({ host, origin: `https://${host}` });
  if (cookies.size) headers.set('cookie', [...cookies].map(([name, value]) => `${name}=${value}`).join('; '));
  if (body !== undefined) {
    headers.set('content-type', 'application/json');
    headers.set('x-csrf-token', csrfToken);
  }
  const response = await fetch(`${origin}${path}`, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  for (const value of response.headers.getSetCookie()) {
    const pair = value.split(';', 1)[0];
    const separator = pair.indexOf('=');
    if (separator > 0) cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
  }
  return response;
}

async function bootstrap() {
  const response = await request('/auth/csrf');
  if (!response.ok) throw new Error(`CSRF bootstrap returned ${response.status}`);
  csrfToken = (await response.json()).requestToken;
  if (!csrfToken) throw new Error('CSRF bootstrap returned no request token.');
}

async function send(path, body) {
  await bootstrap();
  const response = await request(path, { method: 'POST', body });
  return response;
}

async function latestMessage(previousCount) {
  for (let attempt = 0; attempt < 30; attempt++) {
    const files = (await readdir(messageDirectory)).filter(file => file.endsWith('.txt')).sort();
    if (files.length > previousCount) return await readFile(`${messageDirectory}/${files.at(-1)}`, 'utf8');
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  throw new Error('Authenticated TLS SMTP relay did not receive the expected message.');
}

function tokenFromMessage(message) {
  const link = message.match(/https:\/\/[^\s<>]+/u)?.[0]?.replace(/[),.;]+$/u, '');
  if (!link) throw new Error('SMTP message did not contain an account link.');
  const token = new URL(link).searchParams.get('token');
  if (!token) throw new Error('SMTP account link did not contain a token.');
  return token;
}

const email = `compose-smtp-${crypto.randomUUID()}@example.invalid`;
const password = 'ChangedPassword456';
const initialPassword = 'InitialPassword123';

let messageCount = (await readdir(messageDirectory)).filter(file => file.endsWith('.txt')).length;
const registration = await send('/auth/register', {
  email,
  password: initialPassword,
  displayName: 'SMTP deployment check',
  returnTo: '/workspace'
});
if (registration.status !== 202) throw new Error(`SMTP-enabled registration returned ${registration.status}`);
const confirmationToken = tokenFromMessage(await latestMessage(messageCount));
messageCount++;

const confirmation = await send('/auth/confirmation/complete', { email, token: confirmationToken });
if (confirmation.status !== 204) throw new Error(`Email confirmation returned ${confirmation.status}`);

const recovery = await send('/auth/password/forgot', { email });
if (recovery.status !== 202) throw new Error(`Password recovery request returned ${recovery.status}`);
const resetToken = tokenFromMessage(await latestMessage(messageCount));
const reset = await send('/auth/password/reset', { email, token: resetToken, newPassword: password });
if (reset.status !== 204) throw new Error(`Password reset returned ${reset.status}`);

const oldPasswordLogin = await send('/auth/login', { email, password: initialPassword, returnTo: '/workspace' });
if (oldPasswordLogin.status !== 401) throw new Error(`Login with the old password returned ${oldPasswordLogin.status}`);
const login = await send('/auth/login', { email, password, returnTo: '/workspace' });
if (login.status !== 200) throw new Error(`Login after SMTP recovery returned ${login.status}`);
await bootstrap();
const deletion = await request('/api/v1/account', {
  method: 'DELETE',
  body: { password }
});
if (deletion.status !== 202) {
  const problem = await deletion.json();
  throw new Error(`Confirmed account deletion returned ${deletion.status} (${problem.code || 'no problem code'})`);
}
const deletedAccountAccess = await request('/api/v1/account');
if (deletedAccountAccess.status !== 401) throw new Error(`Deleted account access returned ${deletedAccountAccess.status}`);

console.log('Authenticated TLS SMTP confirmation/recovery, old-password invalidation and account deletion passed.');
