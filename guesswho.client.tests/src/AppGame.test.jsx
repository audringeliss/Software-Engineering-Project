import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import App from '../../guesswho.client/src/App';

const ROOM_KEY = 'guesswhoRoomSession';
const session = { roomCode: 'ABC123', playerId: 'p1', role: 'creator', playerName: 'alice' };
const board = ['Lion', 'Tiger', 'Bear', 'Wolf'].map((name, i) => ({
  id: String(i + 1),
  name,
  imageUrl: `${name}.png`,
  isFlipped: false,
}));
const alice = { playerId: 'p1', name: 'alice', role: 'creator', isHost: true, openCardsCount: 4, connectionStatus: 'online' };
const bob = { playerId: 'p2', name: 'Bob', role: 'joiner', openCardsCount: 3, connectionStatus: 'online' };
const cara = { playerId: 'p3', name: 'Cara', role: 'joiner2', openCardsCount: 4, connectionStatus: 'online' };
const dan = { playerId: 'p4', name: 'Dan', role: 'joiner3', openCardsCount: 4, connectionStatus: 'online' };

let roomState;
let actions;

const reply = (body, ok = true, status = ok ? 200 : 400) => ({
  ok,
  status,
  json: async () => body,
  text: async () => (typeof body === 'string' ? body : JSON.stringify(body)),
});

const playing = (overrides = {}) => ({
  status: 'Playing',
  playerId: 'p1',
  role: 'creator',
  gameMode: 'EveryoneVsEveryone',
  roundNumber: 1,
  category: 'animals',
  board,
  boardSize: 4,
  players: [alice, bob],
  currentTurnPlayerId: 'p1',
  hasSelectedTarget: true,
  myTargetCard: board[0],
  questionHistory: [],
  serverTime: new Date().toISOString(),
  ...overrides,
});

const callsTo = (path) => fetch.mock.calls.filter(([url]) => url.split('?')[0].endsWith(path));
const bodyOf = (path) => JSON.parse(callsTo(path).at(-1)[1].body);

async function enterRoom(state) {
  roomState = state;
  localStorage.setItem(ROOM_KEY, JSON.stringify(session));
  const user = userEvent.setup();
  render(<App />);
  await user.click(screen.getByRole('button', { name: 'Resume session' }));
  return user;
}

describe('App game flow', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    sessionStorage.setItem('guesswhoAuthSession', JSON.stringify({ username: 'alice', accessToken: 'token' }));
    roomState = null;
    actions = {};
    vi.stubGlobal('fetch', vi.fn(async (url, options) => {
      const path = url.split('?')[0];
      if (path === '/api/cards/categories') return reply(['animals', 'people']);
      if (path === '/api/cards') return reply(board);
      if (path.endsWith('/chat')) return reply([]);
      const action = Object.keys(actions).find((key) => path.endsWith(key));
      if (action) return actions[action](options);
      return reply(roomState);
    }));
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('creates a room, shows the waiting roster and copies the code', async () => {
    const user = userEvent.setup();
    const writeText = vi.spyOn(navigator.clipboard, 'writeText').mockResolvedValue();
    roomState = { status: 'WaitingForPlayer', playerId: 'p1', role: 'creator', players: [alice, bob], targetPlayerCount: 3 };
    actions['/api/rooms'] = () => reply({ roomCode: 'NEW123', playerId: 'p1', role: 'creator', room: {} });
    render(<App />);

    await user.click(screen.getByRole('button', { name: /create a room/i }));
    await user.click(screen.getByRole('button', { name: /3 players/i }));
    await user.click(screen.getByRole('button', { name: /open 3-player/i }));

    expect(await screen.findByText('NEW123')).toBeInTheDocument();
    expect(JSON.parse(localStorage.getItem(ROOM_KEY))).toMatchObject({ roomCode: 'NEW123', playerId: 'p1' });
    expect(bodyOf('/api/rooms')).toMatchObject({ maxPlayers: 3, gameMode: 'EveryoneVsEveryone' });

    await user.click(screen.getByRole('button', { name: 'Copy Code' }));
    expect(writeText).toHaveBeenCalledWith('NEW123');
    expect(await screen.findByRole('button', { name: 'Copied!' })).toBeInTheDocument();

    actions['/start'] = () => reply({ ...roomState, status: 'WaitingForCategory' });
    roomState = { ...roomState, status: 'WaitingForCategory' };
    await user.click(await screen.findByRole('button', { name: 'Start Now with 2 Players' }));
    expect(await screen.findByText('Choose & suggest a category')).toBeInTheDocument();
  });

  it('shows room creation errors and can go back to the lobby', async () => {
    const user = userEvent.setup();
    actions['/api/rooms'] = () => reply({ message: 'Server is full' }, false);
    render(<App />);
    await user.click(screen.getByRole('button', { name: /create a room/i }));
    await user.click(screen.getByRole('button', { name: /open 2-player/i }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Server is full');

    await user.click(screen.getByRole('button', { name: /← back/i }));
    expect(screen.getByText('Welcome back, alice')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('joins an existing room from the lobby', async () => {
    const user = userEvent.setup();
    roomState = { status: 'WaitingForPlayer', playerId: 'p2', role: 'joiner', players: [bob], targetPlayerCount: 2 };
    actions['/join'] = () => reply({ roomCode: 'JOIN01', playerId: 'p2', role: 'joiner', room: roomState });
    render(<App />);
    await user.type(screen.getByLabelText('Room code'), 'join01');
    await user.click(screen.getByRole('button', { name: 'Join room' }));
    expect(await screen.findByText('JOIN01')).toBeInTheDocument();
    expect(screen.getByText('Waiting for players (1 / 2)')).toBeInTheDocument();
  });

  it('switches teams while waiting and reports failures', async () => {
    const user = await enterRoom({
      status: 'WaitingForPlayer',
      playerId: 'p1',
      role: 'creator',
      gameMode: 'TeamGuessWho',
      players: [{ ...alice, teamKey: 'teamA' }],
    });
    actions['/switch-team'] = () => reply('Team is full', false);
    await user.click(await screen.findByRole('button', { name: 'Switch Team' }));
    expect(await screen.findByText('Team is full')).toBeInTheDocument();

    const switched = { ...roomState, players: [{ ...alice, teamKey: 'teamB' }] };
    roomState = switched;
    actions['/switch-team'] = () => reply(switched);
    await user.click(screen.getByRole('button', { name: 'Switch Team' }));
    expect(await screen.findByText('alice (Team B)')).toBeInTheDocument();
  });

  it('returns to the lobby when the saved room no longer exists, then forgets it', async () => {
    actions['/state'] = () => reply('', false, 404);
    const user = await enterRoom(null);
    expect(await screen.findByText(/saved room is no longer available/i)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Forget saved session' }));
    expect(localStorage.getItem(ROOM_KEY)).toBeNull();
    expect(screen.getByText('No saved room')).toBeInTheDocument();
  });

  it('proposes a category', async () => {
    const waiting = { status: 'WaitingForCategory', playerId: 'p1', role: 'creator', players: [alice, bob] };
    const user = await enterRoom(waiting);
    actions['/category/propose'] = () => {
      roomState = { ...waiting, status: 'CategoryProposed', proposedCategory: 'animals', proposedCategoryByPlayerId: 'p1' };
      return reply(roomState);
    };
    await user.click(await screen.findByRole('button', { name: /animals/i }));
    await user.click(await screen.findByRole('button', { name: 'Suggest Animals (4 cards)' }));
    expect(await screen.findByText('WAITING FOR OTHER PLAYERS')).toBeInTheDocument();
    expect(bodyOf('/category/propose')).toEqual({ playerId: 'p1', category: 'animals', boardSize: null });
  });

  it('accepts a category and locks in a secret card', async () => {
    const proposed = {
      status: 'CategoryProposed',
      playerId: 'p1',
      role: 'creator',
      players: [alice, bob],
      proposedCategory: 'animals',
      proposedCategoryByPlayerId: 'p2',
    };
    const picking = { ...proposed, status: 'SelectingTarget', category: 'animals', board, hasSelectedTarget: false };
    const user = await enterRoom(proposed);
    actions['/category/respond'] = () => {
      roomState = picking;
      return reply(picking);
    };
    const accept = await screen.findByRole('button', { name: 'Accept Category' });
    await waitFor(() => expect(accept).toBeEnabled());
    await user.click(accept);

    await user.click(await screen.findByRole('option', { name: /tiger/i }));
    actions['/select-target'] = () => {
      roomState = { ...picking, hasSelectedTarget: true, myTargetCard: board[1] };
      return reply(roomState);
    };
    await user.click(screen.getByRole('button', { name: 'Lock In Secret Card' }));
    expect(await screen.findByText('Your Secret Card: Tiger')).toBeInTheDocument();
    expect(bodyOf('/select-target')).toEqual({ playerId: 'p1', category: 'animals', targetId: '2' });
  });

  it('asks a question and shows the answer pop-up', async () => {
    const user = await enterRoom(playing());
    const asked = playing({ pendingQuestion: 'Is it big?', pendingQuestionAskedByPlayerId: 'p1', pendingQuestionTargetPlayerId: 'p2' });
    actions['/questions'] = () => {
      roomState = asked;
      return reply(asked);
    };
    await user.type(await screen.findByPlaceholderText('Ask a Yes/No question...'), 'Is it big?');
    await user.click(screen.getByRole('button', { name: 'Ask Question' }));
    expect(await screen.findByText('Waiting for Bob to answer: "Is it big?"')).toBeInTheDocument();
    expect(bodyOf('/questions')).toEqual({ playerId: 'p1', questionText: 'Is it big?', targetPlayerId: 'p2' });

    roomState = playing({
      currentTurnPlayerId: 'p2',
      questionHistory: [{ question: 'Is it big?', askedByPlayerId: 'p1', targetPlayerId: 'p2', answer: 'true' }],
    });
    expect(await screen.findByText('Bob replied:', {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.getByText('TRUE')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close answer pop-up' }));
    expect(screen.queryByText('Bob replied:')).not.toBeInTheDocument();
    expect(screen.getByText('Bob can ask a question or make a guess now.')).toBeInTheDocument();
  });

  it.each([
    ['True', true],
    ['False', false],
  ])('answers an incoming question with %s', async (label, isTrue) => {
    const user = await enterRoom(playing({
      currentTurnPlayerId: 'p2',
      pendingQuestion: 'Does it roar?',
      pendingQuestionAskedByPlayerId: 'p2',
      pendingQuestionTargetPlayerId: 'p1',
    }));
    const dialog = await screen.findByRole('dialog', { name: 'Answer the question' });
    expect(within(dialog).getByText('Bob is waiting for your answer.')).toBeInTheDocument();
    expect(within(dialog).getByText('Lion')).toBeInTheDocument();
    actions['/answers'] = () => {
      roomState = playing();
      return reply(roomState);
    };
    await user.click(within(dialog).getByRole('button', { name: label }));
    await waitFor(() => expect(bodyOf('/answers')).toEqual({ playerId: 'p1', isTrue }));
    expect(screen.queryByRole('dialog', { name: 'Answer the question' })).not.toBeInTheDocument();
  });

  it('wins with a correct guess, requests a rematch and leaves', async () => {
    const user = await enterRoom(playing());
    await user.click(await screen.findByRole('button', { name: 'Guess their card' }));
    actions['/guess'] = () => {
      roomState = playing({ status: 'GameOver', winnerPlayerId: 'p1', winnerName: 'alice', opponentTargetCard: board[2] });
      return reply(roomState);
    };
    const modal = screen.getByText("Guess Bob's Secret Card").parentElement;
    await user.click(within(modal).getByText('Bear'));
    await user.click(within(modal).getByRole('button', { name: 'Confirm Guess' }));

    expect(await screen.findByText('Victory!')).toBeInTheDocument();
    expect(bodyOf('/guess')).toEqual({ playerId: 'p1', cardId: '3', targetPlayerId: 'p2' });
    expect(screen.getByText('Guessed ✓')).toBeInTheDocument();
    expect(screen.getByText('Bear')).toBeInTheDocument();

    actions['/rematch'] = () => {
      roomState = { ...roomState, rematchAcceptedPlayerIds: ['p1'] };
      return reply(roomState);
    };
    await user.click(screen.getByRole('button', { name: 'Rematch (0/2)' }));
    expect(await screen.findByRole('button', { name: 'Waiting for others (1/2)...' })).toBeDisabled();

    await user.click(within(screen.getByRole('region', { name: 'Game Over Summary' })).getByRole('button', { name: 'Back to Lobby' }));
    expect(screen.getByText('Welcome back, alice')).toBeInTheDocument();
  });

  it('resets local state when a rematch starts a new round', async () => {
    await enterRoom(playing({ status: 'GameOver', winnerPlayerId: 'p2', winnerName: 'Bob' }));
    expect(await screen.findByText('Bob Won!')).toBeInTheDocument();
    roomState = { status: 'WaitingForCategory', playerId: 'p1', role: 'creator', roundNumber: 2, players: [alice, bob] };
    expect(await screen.findByText('Choose & suggest a category', {}, { timeout: 4000 })).toBeInTheDocument();
  });

  it('explains wrong guesses by me and by the opponent', async () => {
    const wrong = (id, by, turn) => playing({
      lastWrongGuessId: id,
      lastWrongGuessByPlayerId: by,
      lastWrongGuessCardName: 'Wolf',
      lastWrongGuessCardImageUrl: 'wolf.png',
      currentTurnPlayerId: turn,
    });
    const user = await enterRoom(wrong('g1', 'p1', 'p2'));
    expect(await screen.findByText('Wrong guess — Wolf')).toBeInTheDocument();
    expect(screen.getByText("Bob's turn to ask or guess.")).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close wrong guess pop-up' }));

    roomState = wrong('g2', 'p2', 'p1');
    expect(await screen.findByText('Bob guessed Wolf — Wrong!', {}, { timeout: 4000 })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Got it' }));
    expect(screen.queryByText('Bob guessed Wolf — Wrong!')).not.toBeInTheDocument();
  });

  it('flips cards, reverts to an error message on failure and resets the board', async () => {
    const user = await enterRoom(playing());
    const flipped = board.map((card) => ({ ...card, isFlipped: card.id === '2' }));
    actions['/cards/flip'] = () => {
      roomState = playing({ board: flipped });
      return reply(roomState);
    };
    await user.click(await screen.findByRole('button', { name: /tiger/i }));
    await waitFor(() => expect(screen.getByText('3 / 4 open')).toBeInTheDocument());
    expect(bodyOf('/cards/flip')).toEqual({ playerId: 'p1', cardId: '2' });

    actions['/cards/flip'] = () => reply('Flip rejected', false);
    await user.click(screen.getByRole('button', { name: /wolf/i }));
    expect(await screen.findByText('Flip rejected')).toBeInTheDocument();

    actions['/reset'] = () => {
      roomState = playing();
      return reply(roomState);
    };
    await user.click(screen.getByRole('button', { name: 'Reset Board' }));
    await waitFor(() => expect(screen.getByText('4 / 4 open')).toBeInTheDocument());
  });

  it.each([
    ['/questions', 'Question refused', async (user) => {
      await user.type(await screen.findByPlaceholderText('Ask a Yes/No question...'), 'Hm?');
      await user.click(screen.getByRole('button', { name: 'Ask Question' }));
    }],
    ['/guess', 'Guess refused', async (user) => {
      await user.click(await screen.findByRole('button', { name: 'Guess their card' }));
      const modal = screen.getByText("Guess Bob's Secret Card").parentElement;
      await user.click(within(modal).getByText('Bear'));
      await user.click(within(modal).getByRole('button', { name: 'Confirm Guess' }));
    }],
    ['/reset', 'Reset refused', async (user) => {
      await user.click(await screen.findByRole('button', { name: 'Reset Board' }));
    }],
  ])('surfaces the server error from %s', async (path, message, perform) => {
    const user = await enterRoom(playing());
    actions[path] = () => reply(message, false);
    await perform(user);
    expect(await screen.findByText(message)).toBeInTheDocument();
  });

  it('peeks at an opponent deck in a multiplayer match', async () => {
    const user = await enterRoom(playing({
      players: [alice, { ...bob, flippedCardIds: ['4'] }, cara],
      opponentFlippedCardIdsByPlayerId: { P3: [] },
    }));
    await user.click(await screen.findByRole('button', { name: "Peek Bob's Deck (3/4)" }));
    const dialog = screen.getByRole('dialog', { name: "Bob's card deck peek" });
    expect(within(dialog).getByText('3 / 4 open')).toBeInTheDocument();
    expect(dialog.querySelectorAll('.is-eliminated')).toHaveLength(1);
    await user.click(within(dialog).getByRole('button', { name: 'Close opponent deck peek' }));

    await user.selectOptions(screen.getByLabelText('Peek:'), 'p3');
    expect(screen.getByRole('button', { name: "Peek Cara's Deck (4/4)" })).toBeInTheDocument();
    await waitFor(() => expect(fetch.mock.calls.some(([url]) => url.includes('peekPlayerId=p3'))).toBe(true));

    await user.selectOptions(screen.getByLabelText('Ask question to:'), 'p3');
    expect(screen.getByText('Asking Cara')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Guess the card of:'), 'p3');
    expect(screen.getByRole('button', { name: "Guess Cara's card" })).toBeEnabled();
  });

  it('notifies bystanders about questions between other players', async () => {
    const user = await enterRoom(playing({
      players: [alice, bob, cara],
      currentTurnPlayerId: 'p2',
      pendingQuestion: 'Is it furry?',
      pendingQuestionAskedByPlayerId: 'p2',
      pendingQuestionTargetPlayerId: 'p3',
    }));
    expect(await screen.findByText('Bob asked Cara:')).toBeInTheDocument();
    expect(screen.getByText('Cara is answering')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close question notification pop-up' }));
    expect(screen.queryByText('Bob asked Cara:')).not.toBeInTheDocument();
    expect(screen.getByText('Bob asked Cara: "Is it furry?".')).toBeInTheDocument();
  });

  it('shows detective scoring and recorded answers', async () => {
    const user = await enterRoom(playing({
      gameMode: 'MysteryDetective',
      players: [alice, bob, cara],
      myScore: 2,
      myBonusPoints: 1,
      currentTurnPlayerId: 'p2',
      pendingQuestion: 'Is it furry?',
      pendingQuestionAskedByPlayerId: 'p2',
      pendingQuestionTargetPlayerIds: ['p1', 'p3'],
      pendingQuestionAnsweredPlayerIds: ['p1'],
    }));
    expect(await screen.findByText('Correct guess! +2 points')).toBeInTheDocument();
    expect(screen.getByText(/includes speed deduction bonus/i)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close correct guess pop-up' }));
    expect(screen.queryByText('Correct guess! +2 points')).not.toBeInTheDocument();
    expect(screen.getByText('Answer sent')).toBeInTheDocument();
    expect(screen.getByText(/your answer is recorded/i)).toBeInTheDocument();
  });

  it('shows team scores, the partner card and the team result', async () => {
    const team = {
      gameMode: 'TeamGuessWho',
      players: [
        { ...alice, teamKey: 'teamA' },
        { ...bob, teamKey: 'teamB' },
        { ...cara, teamKey: 'teamA', targetCard: board[3] },
        { ...dan, teamKey: 'teamB' },
      ],
      teamAScore: 1,
      teamBScore: 0.5,
    };
    await enterRoom(playing(team));
    expect(await screen.findByText('Team A: 1')).toBeInTheDocument();
    expect(screen.getByText('Team B: 0.5')).toBeInTheDocument();
    expect(screen.getByText('Partner (Cara) Card: Wolf')).toBeInTheDocument();
    expect(screen.getByText('Guessed 0 of 2 opponents')).toBeInTheDocument();

    roomState = playing({
      ...team,
      status: 'GameOver',
      winnerTeamKey: 'teamB',
      myGuessedTargetPlayerIds: ['p2'],
      revealedOpponentTargets: [{ playerId: 'p2', targetCard: board[1] }],
    });
    expect(await screen.findByText('Team B Won!', {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.getByText('Team A (Your Team)')).toBeInTheDocument();
    expect(screen.getByText('Teammate Secret Character')).toBeInTheDocument();
    expect(screen.getByText('Guessed ✓')).toBeInTheDocument();
    expect(screen.getByText('Not Guessed')).toBeInTheDocument();
  });

  it('opens statistics, reports expired sign-ins and logs out', async () => {
    const user = userEvent.setup();
    vi.spyOn(console, 'error').mockImplementation(() => {});
    actions['/player-stats/me'] = () => reply({ gamesPlayed: 7, wins: 7, losses: 0, winRate: 1 });
    render(<App />);
    await user.click(screen.getByRole('button', { name: 'View statistics' }));
    expect(await screen.findByText('7 wins · 0 losses')).toBeInTheDocument();
    await user.keyboard('{Escape}');

    actions['/player-stats/me'] = () => reply({}, false, 401);
    await user.click(screen.getByRole('button', { name: 'View statistics' }));
    expect(await screen.findByText(/your sign-in has expired/i)).toBeInTheDocument();
    await user.keyboard('{Escape}');

    await user.click(screen.getByRole('button', { name: 'Log Out' }));
    expect(screen.getByText('Welcome Back!')).toBeInTheDocument();
    expect(sessionStorage.getItem('guesswhoAuthSession')).toBeNull();
  });

  it('reports connection problems and recovers', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    await enterRoom(playing());
    const panel = await screen.findByRole('region', { name: 'Match progress' });
    expect(within(panel).getByRole('status')).toHaveTextContent('Connected');

    fireEvent(window, new Event('offline'));
    expect(within(panel).getByRole('status')).toHaveTextContent('Connection lost');
    fireEvent(window, new Event('online'));
    expect(within(panel).getByRole('status')).toHaveTextContent('Connected');

    actions['/state'] = () => reply('', false, 500);
    await waitFor(() => expect(within(panel).getByRole('status')).toHaveTextContent('Reconnecting…'), { timeout: 4000 });
  });

  it('hides pop-ups automatically', async () => {
    roomState = playing({
      lastWrongGuessId: 'g1',
      lastWrongGuessByPlayerId: 'p2',
      lastWrongGuessCardName: 'Wolf',
      questionHistory: [{ question: 'Is it big?', askedByPlayerId: 'p1', targetPlayerName: 'Bob', answer: 'false' }],
    });
    localStorage.setItem(ROOM_KEY, JSON.stringify(session));
    vi.useFakeTimers();
    render(<App />);
    fireEvent.click(screen.getByRole('button', { name: 'Resume session' }));
    await act(() => vi.advanceTimersByTimeAsync(50));
    expect(screen.getByText('Bob guessed Wolf — Wrong!')).toBeInTheDocument();
    expect(screen.getByText('Bob replied:')).toBeInTheDocument();

    await act(() => vi.advanceTimersByTimeAsync(5500));
    expect(screen.queryByText('Bob guessed Wolf — Wrong!')).not.toBeInTheDocument();
    await act(() => vi.advanceTimersByTimeAsync(3500));
    expect(screen.queryByText('Bob replied:')).not.toBeInTheDocument();
  });

  it('shows the error boundary when rendering crashes', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    await enterRoom(playing({ rematchAcceptedPlayerIds: 5 }));
    expect(await screen.findByText('Render Error')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reload App' })).toBeInTheDocument();
  });
});
