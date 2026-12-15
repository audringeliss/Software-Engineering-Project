import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import Auth from '../../guesswho.client/src/components/Auth';
import { loginUser, registerUser } from '../../guesswho.client/src/services/authService';

vi.mock('../../guesswho.client/src/services/authService', () => ({
  loginUser: vi.fn(),
  registerUser: vi.fn(),
}));

describe('Auth', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('shows validation errors when submitting empty login fields', async () => {
    const user = userEvent.setup();
    render(<Auth onLoginSuccess={vi.fn()} />);

    await user.click(screen.getByRole('button', { name: /log in/i }));

    expect(await screen.findByText('Email is required.')).toBeInTheDocument();
    expect(screen.getByText('Password is required.')).toBeInTheDocument();
    expect(loginUser).not.toHaveBeenCalled();
  });

  it('calls onLoginSuccess when login succeeds', async () => {
    const user = userEvent.setup();
    const onLoginSuccess = vi.fn();
    loginUser.mockResolvedValueOnce({ username: 'detective_one', message: 'Signed in' });

    render(<Auth onLoginSuccess={onLoginSuccess} />);

    await user.type(screen.getByPlaceholderText('Enter your email'), 'detective@example.com');
    await user.type(screen.getByPlaceholderText('Enter your password'), 'secret123');
    await user.click(screen.getByRole('button', { name: /log in/i }));

    await waitFor(() => {
      expect(loginUser).toHaveBeenCalledWith('detective@example.com', 'secret123');
      expect(onLoginSuccess).toHaveBeenCalledWith('detective_one');
    });
  });

  it('switches to sign up mode, validates fields, and registers a user', async () => {
    const user = userEvent.setup();
    registerUser.mockResolvedValueOnce({ message: 'Registration successful! Please log in.' });

    render(<Auth onLoginSuccess={vi.fn()} />);
    await user.click(screen.getByRole('button', { name: /don't have an account\? sign up!/i }));

    await user.type(screen.getByPlaceholderText('Choose a username'), 'ab');
    await user.type(screen.getByPlaceholderText('Enter your email'), 'bad-email');
    await user.type(screen.getByPlaceholderText('Enter your password'), '123');
    await user.click(screen.getByRole('button', { name: /create account/i }));

    expect(await screen.findByText('Username must be between 3 and 20 characters.')).toBeInTheDocument();
    expect(screen.getByText('Invalid email address format.')).toBeInTheDocument();
    expect(screen.getByText('Password must be at least 6 characters long.')).toBeInTheDocument();

    await user.clear(screen.getByPlaceholderText('Choose a username'));
    await user.type(screen.getByPlaceholderText('Choose a username'), 'alice_01');
    await user.clear(screen.getByPlaceholderText('Enter your email'));
    await user.type(screen.getByPlaceholderText('Enter your email'), 'alice@example.com');
    await user.clear(screen.getByPlaceholderText('Enter your password'));
    await user.type(screen.getByPlaceholderText('Enter your password'), 'password123');
    await user.click(screen.getByRole('button', { name: /create account/i }));

    await waitFor(() => {
      expect(registerUser).toHaveBeenCalledWith('alice_01', 'alice@example.com', 'password123');
      expect(screen.getByText(/registration successful/i)).toBeInTheDocument();
    });
  });
});