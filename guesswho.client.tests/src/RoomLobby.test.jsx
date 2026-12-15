import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import RoomLobby from '../../guesswho.client/src/components/RoomLobby';
import { authFetch } from '../../guesswho.client/src/services/authService';

vi.mock('../../guesswho.client/src/services/authService', () => ({ authFetch: vi.fn() }));

const respond = (ok, text) => authFetch.mockResolvedValueOnce({ ok, text: async () => text });

async function join(user) {
  await user.type(screen.getByLabelText('Room code'), 'abc123');
  await user.click(screen.getByRole('button', { name: 'Join room' }));
}

describe('RoomLobby', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('starts the create flow', async () => {
    const user = userEvent.setup();
    const onRoomReady = vi.fn();
    render(<RoomLobby playerName="alice" onRoomReady={onRoomReady} />);

    await user.click(screen.getByRole('button', { name: /create a room/i }));
    expect(onRoomReady).toHaveBeenCalledWith(expect.objectContaining({ role: 'creator', needsSetup: true }));
    expect(screen.getByText('No active session')).toBeInTheDocument();
  });

  it('joins a room with an upper-cased code', async () => {
    const user = userEvent.setup();
    const onRoomReady = vi.fn();
    respond(true, JSON.stringify({ roomCode: 'ABC123', playerId: 'p2', role: 'joiner', room: { status: 'Playing' } }));
    render(<RoomLobby playerName="bob" onRoomReady={onRoomReady} />);

    await join(user);

    await waitFor(() => expect(onRoomReady).toHaveBeenCalledWith({
      roomCode: 'ABC123',
      playerId: 'p2',
      role: 'joiner',
      room: { status: 'Playing' },
      isNewRoom: false,
      needsSetup: false,
    }));
    expect(authFetch.mock.calls[0][0]).toBe('/api/rooms/ABC123/join');
  });

  it('falls back to the typed code when the response is empty', async () => {
    const user = userEvent.setup();
    const onRoomReady = vi.fn();
    respond(true, '');
    render(<RoomLobby playerName="bob" onRoomReady={onRoomReady} />);

    await join(user);

    await waitFor(() => expect(onRoomReady).toHaveBeenCalledWith(
      expect.objectContaining({ roomCode: 'ABC123', playerId: '', role: 'joiner' })
    ));
  });

  it.each([
    [JSON.stringify({ message: 'Room is full' }), 'Room is full'],
    ['plain failure', 'plain failure'],
    ['', 'Could not join room.'],
  ])('shows join errors for response "%s"', async (body, message) => {
    const user = userEvent.setup();
    const onRoomReady = vi.fn();
    respond(false, body);
    render(<RoomLobby playerName="bob" onRoomReady={onRoomReady} />);

    await join(user);

    expect(await screen.findByRole('alert')).toHaveTextContent(message);
    expect(onRoomReady).not.toHaveBeenCalled();
  });

  it('resumes and forgets a saved session and opens statistics', async () => {
    const user = userEvent.setup();
    const handlers = { onResumeSession: vi.fn(), onForgetSession: vi.fn(), onOpenStatistics: vi.fn() };
    render(<RoomLobby playerName="alice" activeSession={{ roomCode: 'XYZ789' }} {...handlers} />);

    expect(screen.getByText('XYZ789')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Resume session' }));
    await user.click(screen.getByRole('button', { name: 'Forget saved session' }));
    await user.click(screen.getByRole('button', { name: 'View statistics' }));
    Object.values(handlers).forEach((handler) => expect(handler).toHaveBeenCalledTimes(1));
  });

  it('disables every action while busy', () => {
    render(<RoomLobby playerName="alice" disabled isLoadingStatistics />);
    screen.getAllByRole('button').forEach((button) => expect(button).toBeDisabled());
    expect(screen.getByText('Loading statistics…')).toBeInTheDocument();
  });
});
