import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import App from '../../guesswho.client/src/App';
import { getAuthSession } from '../../guesswho.client/src/services/authService';

vi.mock('../../guesswho.client/src/services/authService', () => ({
  authFetch: vi.fn().mockResolvedValue({
    ok: true,
    json: async () => ({}),
  }),
  getAuthSession: vi.fn(),
  logoutUser: vi.fn(),
}));

describe('App', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.clearAllMocks();
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        json: async () => ['animals', 'people'],
      })
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('renders login view when no user session exists', () => {
    getAuthSession.mockReturnValue(null);
    render(<App />);
    expect(screen.getByText('GUESS WHO?')).toBeInTheDocument();
    expect(screen.getByText('Welcome Back!')).toBeInTheDocument();
  });

  it('renders authenticated user badge and fetches categories when signed in', async () => {
    const consoleErrSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
    getAuthSession.mockReturnValue({ username: 'player_one' });

    render(<App />);

    const renderError = screen.queryByText('Render Error');
    if (renderError) {
      const details = consoleErrSpy.mock.calls.map((c) => c[1]?.message || c[0]).join(' | ');
      throw new Error(`App hit ErrorBoundary: ${details}`);
    }

    expect(screen.getByText('player_one')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Log Out' })).toBeInTheDocument();

    await waitFor(() => {
      expect(globalThis.fetch).toHaveBeenCalledWith('/api/cards/categories');
    });
  });
});