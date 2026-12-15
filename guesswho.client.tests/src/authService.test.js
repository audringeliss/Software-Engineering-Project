import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  authFetch,
  getAuthHeaders,
  getAuthSession,
  loginUser,
  logoutUser,
  registerUser,
} from '../../guesswho.client/src/services/authService';

const SESSION_KEY = 'guesswhoAuthSession';

function mockResponse(ok, body) {
  fetch.mockResolvedValueOnce({ ok, json: async () => body });
}

describe('authService', () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.stubGlobal('fetch', vi.fn());
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('returns no session and no headers when nobody is signed in', () => {
    expect(getAuthSession()).toBeNull();
    expect(getAuthHeaders()).toEqual({});
  });

  it('rejects incomplete sessions and discards corrupted ones', () => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify({ username: 'alice' }));
    expect(getAuthSession()).toBeNull();

    sessionStorage.setItem(SESSION_KEY, '{broken');
    expect(getAuthSession()).toBeNull();
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
  });

  it('stores the session on login, sends the token, and clears it on logout', async () => {
    mockResponse(true, { username: 'alice', accessToken: 'token-1' });
    await loginUser('alice@example.com', 'secret123');

    expect(fetch).toHaveBeenCalledWith('/api/auth/login', expect.objectContaining({
      method: 'POST',
      body: JSON.stringify({ email: 'alice@example.com', password: 'secret123' }),
    }));
    expect(getAuthSession()).toEqual({ username: 'alice', accessToken: 'token-1' });

    fetch.mockResolvedValueOnce({ ok: true });
    await authFetch('/api/rooms', { method: 'POST', headers: { 'X-Test': '1' } });
    expect(fetch).toHaveBeenLastCalledWith('/api/rooms', {
      method: 'POST',
      headers: { 'X-Test': '1', Authorization: 'Bearer token-1' },
    });

    logoutUser();
    expect(getAuthSession()).toBeNull();
  });

  it('surfaces login errors without storing a session', async () => {
    mockResponse(false, { message: 'Invalid credentials' });
    await expect(loginUser('a@b.co', 'x')).rejects.toThrow('Invalid credentials');

    mockResponse(false, {});
    await expect(loginUser('a@b.co', 'x')).rejects.toThrow('Login failed');
    expect(getAuthSession()).toBeNull();
  });

  it('registers users and surfaces registration errors', async () => {
    mockResponse(true, { message: 'Created' });
    await expect(registerUser('alice', 'a@b.co', 'secret123')).resolves.toEqual({ message: 'Created' });
    expect(fetch).toHaveBeenCalledWith('/api/auth/register', expect.objectContaining({
      body: JSON.stringify({ username: 'alice', email: 'a@b.co', password: 'secret123' }),
    }));

    mockResponse(false, { message: 'Username taken' });
    await expect(registerUser('alice', 'a@b.co', 'secret123')).rejects.toThrow('Username taken');

    mockResponse(false, {});
    await expect(registerUser('alice', 'a@b.co', 'secret123')).rejects.toThrow('Registration failed');
  });
});
