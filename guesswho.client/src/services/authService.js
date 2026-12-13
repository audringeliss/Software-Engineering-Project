const API_URL = '/api/auth';

// The session lives in sessionStorage (one per browser tab) rather than in a cookie or
// localStorage, so several players logged in on different tabs of one browser stay separate
// and each player's match results are recorded against their own account.
const AUTH_SESSION_KEY = 'guesswhoAuthSession';

export const getAuthSession = () => {
    try {
        const raw = sessionStorage.getItem(AUTH_SESSION_KEY);
        const session = raw ? JSON.parse(raw) : null;
        return session?.accessToken && session?.username ? session : null;
    } catch {
        sessionStorage.removeItem(AUTH_SESSION_KEY);
        return null;
    }
};

export const getAuthHeaders = () => {
    const session = getAuthSession();
    return session ? { Authorization: `Bearer ${session.accessToken}` } : {};
};

export const authFetch = (url, options = {}) =>
    fetch(url, {
        ...options,
        headers: { ...(options.headers || {}), ...getAuthHeaders() },
    });

export const logoutUser = () => {
    sessionStorage.removeItem(AUTH_SESSION_KEY);
};

export const registerUser = async (username, email, password) => {
    const response = await fetch(`${API_URL}/register`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ username, email, password }),
    });

    const data = await response.json();
    if (!response.ok) throw new Error(data.message || 'Registration failed');
    return data;
};

export const loginUser = async (email, password) => {
    const response = await fetch(`${API_URL}/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, password }),
    });

    const data = await response.json();
    if (!response.ok) throw new Error(data.message || 'Login failed');
    sessionStorage.setItem(
        AUTH_SESSION_KEY,
        JSON.stringify({ username: data.username, accessToken: data.accessToken }),
    );
    return data;
};
