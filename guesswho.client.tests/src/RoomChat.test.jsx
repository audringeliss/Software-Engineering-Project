import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import RoomChat from '../../guesswho.client/src/components/RoomChat';

let serverMessages;

const message = (id, senderName, text, extra = {}) => ({ id, senderName, senderId: senderName, text, ...extra });

describe('RoomChat', () => {
  beforeEach(() => {
    localStorage.clear();
    serverMessages = [];
    vi.stubGlobal('fetch', vi.fn(async () => ({
      ok: true,
      json: async () => ({ messages: serverMessages }),
      text: async () => '',
    })));
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('opens, groups messages and distinguishes incoming from outgoing', async () => {
    const user = userEvent.setup();
    serverMessages = [
      message('1', 'Bob Stone', 'hi'),
      message('2', 'Bob Stone', 'again'),
      message('3', 'alice', 'hello'),
      { Id: '4', SenderName: 'Cara', Text: 'legacy' },
    ];
    render(<RoomChat roomCode="ABC" playerId="p1" playerName="alice" />);
    await user.click(screen.getByRole('button', { name: /room chat/i }));

    expect(await screen.findByText('hello')).toBeInTheDocument();
    expect(screen.getAllByText('Bob Stone')).toHaveLength(1);
    expect(screen.getByText('BS')).toBeInTheDocument();
    expect(screen.getByText('CA')).toBeInTheDocument();
    expect(screen.getByText('hello').closest('.msg-row')).toHaveClass('msg-row--outgoing');
    expect(screen.getByText('legacy').closest('.msg-row')).toHaveClass('msg-row--incoming');
  });

  it('sends a trimmed message and clears the draft', async () => {
    const user = userEvent.setup();
    render(<RoomChat roomCode="ABC" playerId="p1" playerName="alice" />);
    await user.click(screen.getByRole('button', { name: /room chat/i }));
    expect(screen.getByText('No messages yet. Say hello!')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled();

    await user.type(screen.getByPlaceholderText('Write a message...'), '  hey  ');
    await user.click(screen.getByRole('button', { name: 'Send' }));

    await waitFor(() => expect(screen.getByPlaceholderText('Write a message...')).toHaveValue(''));
    const post = fetch.mock.calls.find(([, options]) => options?.method === 'POST');
    expect(JSON.parse(post[1].body)).toEqual({ playerId: 'p1', text: 'hey', scope: 'all' });
  });

  it('keeps the draft and shows the error when sending fails', async () => {
    const user = userEvent.setup();
    fetch.mockImplementation(async (url, options) => (
      options?.method === 'POST'
        ? { ok: false, status: 400, text: async () => 'Too long' }
        : { ok: true, json: async () => [] }
    ));
    render(<RoomChat roomCode="ABC" playerId="p1" />);
    await user.click(screen.getByRole('button', { name: /room chat/i }));
    await user.type(screen.getByPlaceholderText('Write a message...'), 'hey');
    await user.click(screen.getByRole('button', { name: 'Send' }));

    expect(await screen.findByText('Too long')).toBeInTheDocument();
    expect(screen.getByPlaceholderText('Write a message...')).toHaveValue('hey');
  });

  it('shows loading failures', async () => {
    const user = userEvent.setup();
    vi.spyOn(console, 'error').mockImplementation(() => {});
    fetch.mockResolvedValue({ ok: false, status: 500, text: async () => 'down' });
    render(<RoomChat roomCode="ABC" playerId="p1" />);
    await user.click(screen.getByRole('button', { name: /room chat/i }));
    expect(await screen.findByText('HTTP 500: down')).toBeInTheDocument();
  });

  it('separates team messages from the all chat', async () => {
    const user = userEvent.setup();
    serverMessages = [
      message('1', 'Bob', 'public'),
      message('2', 'Cara', 'secret plan', { scope: 'Team' }),
    ];
    render(<RoomChat roomCode="ABC" playerId="p1" playerName="alice" isTeamMode teamLabel="Team A" />);
    await user.click(screen.getByRole('button', { name: /team a chat/i }));

    expect(await screen.findByText('public')).toBeInTheDocument();
    expect(screen.queryByText('secret plan')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Team A Only' }));
    expect(await screen.findByText('secret plan')).toBeInTheDocument();
    expect(screen.queryByText('public')).not.toBeInTheDocument();
    await waitFor(() => expect(fetch.mock.calls.some(([url]) => url.includes('scope=team'))).toBe(true));

    await user.click(screen.getByRole('button', { name: 'All Chat' }));
    expect(screen.getByText('public')).toBeInTheDocument();
  });

  it('counts unread messages from others while collapsed', async () => {
    vi.useFakeTimers();
    localStorage.setItem('guesswhoRoomSession', JSON.stringify({ playerName: 'alice', role: 'creator' }));
    serverMessages = [message('0', 'Bob', 'old')];
    render(<RoomChat roomCode="ABC" playerId="p1" />);
    await act(() => vi.advanceTimersByTimeAsync(10));

    serverMessages = [
      ...serverMessages,
      message('1', 'alice', 'mine by name'),
      message('2', 'Someone', 'mine by role', { senderRole: 'Creator' }),
      message('3', 'Bob', 'new one'),
    ];
    await act(() => vi.advanceTimersByTimeAsync(1600));
    expect(screen.getByRole('button', { name: 'Room chat, 1 unread' })).toBeInTheDocument();

    serverMessages = [
      ...serverMessages,
      ...Array.from({ length: 10 }, (_, i) => message(`n${i}`, 'Bob', `m${i}`)),
    ];
    await act(() => vi.advanceTimersByTimeAsync(1600));
    expect(screen.getByText('9+')).toBeInTheDocument();
  });
});
