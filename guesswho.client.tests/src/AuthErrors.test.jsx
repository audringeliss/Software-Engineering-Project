import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import Auth from '../../guesswho.client/src/components/Auth';
import { loginUser } from '../../guesswho.client/src/services/authService';

vi.mock('../../guesswho.client/src/services/authService', () => ({
  loginUser: vi.fn(),
  registerUser: vi.fn(),
}));

async function submitLogin(user) {
  await user.type(screen.getByPlaceholderText('Enter your email'), 'a@example.com');
  await user.type(screen.getByPlaceholderText('Enter your password'), 'secret123');
  await user.click(screen.getByRole('button', { name: 'Log In' }));
}

describe('Auth errors', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it.each([
    ['Email not found', 'Email not found'],
    ['Username is locked', null],
    ['Server unavailable', 'Server unavailable'],
    ['', 'An unexpected error occurred.'],
  ])('does not sign in when the server answers "%s"', async (message, visibleText) => {
    const user = userEvent.setup();
    const onLoginSuccess = vi.fn();
    loginUser.mockRejectedValueOnce(new Error(message));
    render(<Auth onLoginSuccess={onLoginSuccess} />);

    await submitLogin(user);

    if (visibleText) {
      expect(await screen.findByText(visibleText)).toBeInTheDocument();
    }
    expect(loginUser).toHaveBeenCalledTimes(1);
    expect(onLoginSuccess).not.toHaveBeenCalled();
  });

  it('validates username characters and clears errors when switching mode', async () => {
    const user = userEvent.setup();
    render(<Auth onLoginSuccess={vi.fn()} />);
    await user.click(screen.getByRole('button', { name: /sign up/i }));
    await user.click(screen.getByRole('button', { name: 'Create Account' }));
    expect(screen.getByText('Username is required.')).toBeInTheDocument();

    await user.type(screen.getByPlaceholderText('Choose a username'), 'bad name!');
    await user.click(screen.getByRole('button', { name: 'Create Account' }));
    expect(screen.getByText('Only letters, numbers, and underscores allowed.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /already have an account/i }));
    expect(screen.getByText('Welcome Back!')).toBeInTheDocument();
    expect(screen.queryByText('Email is required.')).not.toBeInTheDocument();
  });
});
